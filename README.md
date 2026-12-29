# voice-flow
This is voice-flow, a push-to-talk dictation app for my Apple silicon Mac.
Read README.md and flow.py first.

1. Make a private GitHub repo called voice-flow on my account and push this
   code to it. If gh isn't installed or signed in, walk me through it.
2. Run it with `uv run flow.py` and fix whatever breaks. It's only been tested
   with a fake mic and fake macOS APIs, never on a real Mac. I'll turn on the
   permissions and test the hotkey when you tell me to.
3. Once it works, turn it into a real Mac app (Voice Flow.app) I can
   double-click, with no terminal open. It needs a microphone usage
   description in Info.plist, and it should ask for Input Monitoring and
   Accessibility under its own name.

Commit after each step works.
