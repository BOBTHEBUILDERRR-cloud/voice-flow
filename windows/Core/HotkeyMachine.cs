namespace VoiceFlow;

public enum KeyEvent { Down, Up, Escape, Space, OtherKey, TapTimeout }
public enum HotkeyAction { None, Start, Lock, Finish, Cancel, WaitForSecondTap, SetMode }

/// <summary>
/// Decides what key presses mean. No system calls, so it can be tested directly.
/// Same rules as HotkeyMachine in the Mac app.
/// </summary>
public sealed class HotkeyMachine
{
    enum State { Idle, Holding, Tapped, Locked, WaitingForRelease }

    public const double TapLength = 0.25;
    State state = State.Idle;
    double since;

    public (HotkeyAction Action, bool Swallow) Handle(KeyEvent e, double at)
    {
        switch (state, e)
        {
            case (State.Idle, KeyEvent.Down):
            case (State.WaitingForRelease, KeyEvent.Down):      // missed the release
                state = State.Holding;
                since = at;
                return (HotkeyAction.Start, false);
            case (State.Holding, KeyEvent.Up):
                if (at - since < TapLength) { state = State.Tapped; return (HotkeyAction.WaitForSecondTap, false); }
                state = State.Idle;
                return (HotkeyAction.Finish, false);
            case (State.Holding, KeyEvent.Space):
                state = State.Locked;
                return (HotkeyAction.Lock, true);
            case (State.Holding, KeyEvent.OtherKey):            // the key is being used for a normal shortcut
                state = State.WaitingForRelease;
                return (HotkeyAction.Cancel, false);
            case (State.Tapped, KeyEvent.Down):
                state = State.Locked;
                return (HotkeyAction.Lock, false);
            case (State.Tapped, KeyEvent.TapTimeout or KeyEvent.OtherKey or KeyEvent.Space):
                state = State.Idle;
                return (HotkeyAction.Cancel, false);
            case (State.Locked, KeyEvent.Down):
                state = State.WaitingForRelease;
                return (HotkeyAction.Finish, false);
            case (State.Holding, KeyEvent.Escape):
                state = State.WaitingForRelease;
                return (HotkeyAction.Cancel, true);
            case (State.Locked or State.Tapped, KeyEvent.Escape):
                state = State.Idle;
                return (HotkeyAction.Cancel, true);
            case (State.WaitingForRelease, KeyEvent.Up):
                state = State.Idle;
                return (HotkeyAction.None, false);
            default:
                return (HotkeyAction.None, false);
        }
    }

    public bool IsHolding => state == State.Holding;
    /// <summary>Started by clicking instead of holding the key.</summary>
    public void ForceLock() => state = State.Locked;
    public void Reset() => state = State.Idle;
}
