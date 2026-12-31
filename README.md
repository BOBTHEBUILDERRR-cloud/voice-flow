# voice-flow

**[Download Voice Flow for Mac and Windows](https://bobthebuilderrr-cloud.github.io/voice-flow/)**

The Windows app's code is on the [`windows` branch](https://github.com/BOBTHEBUILDERRR-cloud/voice-flow/tree/windows).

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

## The app

A native Swift app. Speech recognition and AI both run on the Mac by default, so
there are no accounts, keys or costs. Needs macOS 26 or later on Apple silicon, and Apple
Intelligence for the AI parts. This replaces the `flow.py` plan above, since that
file was never committed.

    ./build.sh    # makes dist/Voice Flow.app
    ./check.sh    # runs the checks and saves a picture of every screen

| Keys | What it does |
|---|---|
| Hold Right Option | Dictate, release to paste |
| Double-tap Right Option | Hands-free, tap again to finish |
| Right Option + Control | Edit the selected text by voice |
| Right Option + Shift | Ask the AI a question; it answers out loud |
| Esc | Cancel, or stop it talking |

It needs Microphone and Accessibility permission. Input Monitoring isn't needed.
The app isn't signed with an Apple developer certificate, so macOS
asks for Accessibility again after each new build.

### Updates

After the first install, `./build.sh` is enough: the installed app notices the new build
within a minute and offers **Update** on Home, in Settings and in the menu bar. Turn
Accessibility on again after each update, because macOS ties it to the exact build.

### Your own voice

Spoken answers can use Apple's Personal Voice: Settings > Voice answers > Use my Personal Voice.

### Smarter AI (optional)

Settings > Ask and Edit picks the AI:

- **Built-in**: Apple's on-device model. Free, private, no limits, basic.
- **Groq**: free with your own Groq key, up to a daily limit. When the limit runs out or
  the Mac is offline, the built-in AI answers instead.
- **Claude**: your own Claude API key, billed by Anthropic. Can search the web.

With Groq or Claude, your questions, edit instructions and selected text are sent to that
company. Dictation always runs on the Mac. Keys are kept in the macOS Keychain.

Data is stored in `~/Library/Application Support/VoiceFlow`.

## Credits

- Natural voices: [Pocket TTS](https://huggingface.co/kyutai/pocket-tts) by Kyutai, CC BY 4.0. Its voices come from recordings that include the VCTK corpus (CC BY 4.0).
- Speech recognition on Windows: Whisper by OpenAI, through whisper.cpp and Whisper.net (MIT).
- Headline font: Bricolage Grotesque, SIL Open Font License.
