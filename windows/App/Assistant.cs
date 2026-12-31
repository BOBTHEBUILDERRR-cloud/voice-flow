using System.Windows.Threading;

namespace VoiceFlow;

/// <summary>Answers questions with the chosen AI and remembers the conversation until it's cleared. Use it from the window's thread.</summary>
sealed class Assistant
{
    public sealed class Exchange(string question, string? context)
    {
        public string Question => question;
        public string? Context => context;
        public string Answer = "";
        public bool Failed;
        public IReadOnlyList<Source> Sources = [];
    }

    readonly Func<CloudAI?> ai;
    readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    CancellationTokenSource? stop;
    public Speaker Speaker { get; }
    public List<Exchange> Turns { get; } = [];
    public bool Busy { get; private set; }
    public bool Searching { get; private set; }
    /// <summary>True from a spoken question until its answer has been read out.</summary>
    public bool Aloud { get; private set; }
    public event Action? Changed;

    public Assistant(Func<CloudAI?> ai, Speaker speaker)
    {
        this.ai = ai;
        Speaker = speaker;
        speaker.Changed += () => ui.BeginInvoke(() => { if (!speaker.Speaking && !Busy) Aloud = false; Changed?.Invoke(); });
    }

    public async void Ask(string question, string? context = null, bool aloud = false)
    {
        question = question.Trim();
        if (question == "" || Busy) return;
        StopSpeaking();
        var earlier = Turns.Where(t => !t.Failed && t.Answer != "").Select(t => new Turn(t.Question, t.Context, t.Answer)).ToList();
        var turn = new Exchange(question, context);
        Turns.Add(turn);
        if (ai() is not { } client)
        {
            turn.Answer = "Asking needs an AI. Groq is free and takes about a minute to set up: open Settings and look for “AI”.";
            turn.Failed = true;
            Changed?.Invoke();
            return;
        }
        Busy = true;
        if (aloud) { Aloud = true; Speaker.Begin(); }
        Changed?.Invoke();
        var mine = stop = new CancellationTokenSource();
        try
        {
            var reply = await Task.Run(() => client.Answer(earlier, question, context, aloud, part => ui.BeginInvoke(() =>
            {
                if (mine.IsCancellationRequested || !Busy || Turns.LastOrDefault() != turn) return;
                turn.Answer = part.Text;
                Searching = part.Searching;
                if (Aloud) Speaker.Feed(part.Text);
                Changed?.Invoke();
            }), mine.Token), mine.Token);
            if (mine.IsCancellationRequested) return;
            (turn.Answer, turn.Sources) = (reply.Text.Trim(), reply.Sources);
            if (turn.Answer == "") (turn.Answer, turn.Failed) = ("I couldn't come up with an answer to that.", true);
        }
        catch (Exception e)
        {
            if (mine.IsCancellationRequested) return;
            (turn.Answer, turn.Failed) = (e is FlowException ? e.Message : "Something went wrong. Try again.", true);
        }
        Busy = Searching = false;
        if (Aloud) Speaker.Feed(turn.Answer, final: true);
        Changed?.Invoke();
    }

    public void Stop()
    {
        StopSpeaking();
        if (!Busy) return;
        stop?.Cancel();
        Busy = Searching = false;
        if (Turns.LastOrDefault() is { Answer: "" } t) (t.Answer, t.Failed) = ("Stopped.", true);
        Changed?.Invoke();
    }

    public void Clear() { Stop(); Turns.Clear(); Changed?.Invoke(); }

    /// <summary>Goes quiet. An answer that's still being written carries on in the chat.</summary>
    public void StopSpeaking() { Aloud = false; Speaker.Stop(); }

    public void ToggleSpeaking()
    {
        if (Speaker.Speaking) { StopSpeaking(); Changed?.Invoke(); }
        else if (Turns.LastOrDefault()?.Answer is { Length: > 0 } a) { Speaker.Begin(); Speaker.Feed(a, final: true); }
    }
}
