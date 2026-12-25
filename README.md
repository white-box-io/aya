<p align="center">
  <img src="media/banner.png" alt="Aya. Talk to your Windows PC. She does the clicking." width="100%">
</p>

<h1 align="center">Aya works your Windows apps for you</h1>

<h3 align="center">Tap Right Ctrl twice and say what you want.<br>She opens, types, clicks and finds.</h3>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-2F8FE8" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/license-AGPL%203.0-1B74CC" alt="License: AGPL 3.0">
  <a href="https://github.com/white-box-io/aya/releases/latest"><img src="https://img.shields.io/badge/download-installer-2F8FE8" alt="Download the installer"></a>
</p>

<p align="center">
  <img src="media/demo.webp" alt="Aya writes a shopping list in Notepad, then asks before sending it" width="720">
</p>

<br>

<h2 align="center">What she does</h2>

<table>
  <tr>
    <td width="50%"><img src="media/listens.png" alt="Aya listening at the top of the screen"></td>
    <td width="50%"><img src="media/asks.png" alt="Aya asking before sending a list, with Deny and Allow buttons"></td>
  </tr>
  <tr>
    <td align="center" valign="top"><h3>Listens</h3><p>Your words appear as you talk. After a few quiet seconds the microphone closes by itself.</p></td>
    <td align="center" valign="top"><h3>Asks first</h3><p>She is told to stop and ask before anything is sent, deleted or paid for.</p></td>
  </tr>
  <tr>
    <td><img src="media/guides.png" alt="Aya pointing at the menu button in Calculator"></td>
    <td><img src="media/settings-voice.png" alt="Aya's voice settings"></td>
  </tr>
  <tr>
    <td align="center" valign="top"><h3>Guides</h3><p>Say "show me" and she points at the right button, then lets you click it.</p></td>
    <td align="center" valign="top"><h3>Speaks</h3><p>The Windows voice works from the start. Install Kokoro for a more natural offline voice, or add an online one with your own key.</p></td>
  </tr>
</table>

<h3 align="center">She remembers too</h3>

<p align="center">Tell her once that Ani's files go in the Clients folder.<br>Next time, "save this for Ani" is enough.</p>

<br>

<h2 align="center">Try saying</h2>

<table align="center">
  <tr><th align="center">You say</th><th align="center">Aya</th></tr>
  <tr><td align="center">"Open Notepad and write my shopping list"</td><td align="center">opens it and types the list</td></tr>
  <tr><td align="center">"Show me where to change the volume"</td><td align="center">points at the button, you click</td></tr>
  <tr><td align="center">"Guide me to turn on dark mode, one step at a time"</td><td align="center">shows one step, then waits for you</td></tr>
  <tr><td align="center">"When I say browser, I mean Chrome"</td><td align="center">remembers it for next time</td></tr>
  <tr><td align="center">"What do you know about me?"</td><td align="center">tells you, and forgets what you ask her to</td></tr>
</table>

<p align="center">Keep working while she does. She has her own cursor, and waits when you are typing.<br>Press <b>Esc twice</b> to stop her.</p>

<br>

<h2 align="center">Bring your own AI</h2>

<p align="center">Aya uses the AI tools already signed in on your PC: <b>Claude, Codex, OpenCode</b> and <b>Antigravity</b>.<br>You can also add any OpenAI-compatible API with your own key.<br>When one reaches its limit, the next takes over.</p>

<p align="center">
  <img src="media/settings-ai.png" alt="Choosing Claude, Codex, OpenCode or Antigravity in Aya's settings" width="720">
</p>

<h3 align="center">It works the other way too</h3>

<p align="center">Aya has her own MCP address, so VS Code and other AI apps can use her memory and,<br>if you allow it, control your PC through her.</p>

<p align="center">
  <img src="media/settings-connect.png" alt="Aya's MCP address and the switches for each connected AI" width="720">
</p>

<br>

<h2 align="center">You decide how much she may do</h2>

<table align="center">
  <tr><th align="center">Level</th><th align="center">What it means</th></tr>
  <tr><td align="center"><b>Ask first</b></td><td align="center">Asks before every action</td></tr>
  <tr><td align="center"><b>Auto</b></td><td align="center">Works by herself, with Aya's own tools</td></tr>
  <tr><td align="center"><b>Full access</b></td><td align="center">No limits, including files and commands</td></tr>
</table>

<p align="center">
  <img src="media/settings-control.png" alt="Aya's access levels" width="720">
</p>

<br>

<h2 align="center">Your privacy</h2>

<p align="center">
  <b>Your voice stays on your PC.</b> Speech becomes text on your own computer. The recording is not uploaded.<br>
  <b>Your words go to the AI you choose,</b> along with the text she reads from the app she is working in.<br>
  <b>No live video of your screen.</b> She takes a single picture only when the text is not enough.<br>
  <b>Answers go to a voice service</b> only if you add an online voice.<br>
  <b>Memory is a set of plain files</b> on your PC. Read, change or delete them whenever you like.<br>
  <b>Your API and voice keys</b> are kept in Windows Credential Manager, not in a settings file.
</p>

<br>

<h2 align="center">What you need</h2>

<p align="center">
  Windows 10 or 11<br>
  One of the supported AI tools, signed in, or an API key<br>
  About 740 MB of free memory while she listens, about 105 MB while she rests<br>
  English for talking to her. Other languages are not supported yet.
</p>

<br>

<h2 align="center">Download</h2>

<p align="center"><a href="https://github.com/white-box-io/aya/releases/latest"><b>Get the installer</b></a>, about 500 MB with the speech model inside.<br>It is not signed yet, so Windows may warn you. Choose <b>More info → Run anyway</b> if you trust it.</p>

<br>

<h2 align="center">Build it yourself</h2>

<p align="center">You need the <a href="https://dotnet.microsoft.com/download">.NET 10 SDK</a>, <a href="https://rustup.rs">Rust</a> with the Visual Studio C++ build tools, and PowerShell 7.</p>

```powershell
git clone https://github.com/white-box-io/aya
cd aya
pwsh voice/get-models.ps1                      # speech model, 662 MB
dotnet build control -c Release                # reads and controls apps
dotnet build voice -c Release -r win-x64       # listens and speaks
cd app/src-tauri
cargo build
target/debug/aya.exe
```

<table align="center">
  <tr><th align="center">Folder</th><th align="center">What is in it</th></tr>
  <tr><td align="center"><code>app</code></td><td align="center">Aya herself: Tauri, Rust, plain HTML, CSS and JS</td></tr>
  <tr><td align="center"><code>control</code></td><td align="center">C# program that reads and controls Windows apps, and the MCP server</td></tr>
  <tr><td align="center"><code>voice</code></td><td align="center">C# program for listening and speaking</td></tr>
</table>

<br>

<h2 align="center">Questions</h2>

<h3 align="center">Is Aya open source?</h3>
<p align="center">Yes, under the <a href="LICENSE">GNU AGPL 3.0</a>. Use it, change it and share it. If you share a changed version, share its source too and keep the credit in <a href="NOTICE">NOTICE</a>.</p>

<h3 align="center">Does it cost anything?</h3>
<p align="center">Aya does not charge you. Your AI tool or voice service may have its own limits and prices.</p>

<h3 align="center">Found a bug, or want a feature?</h3>
<p align="center">Open an issue and say what you asked her and what happened.</p>

<br>

<h2 align="center">Thanks</h2>

<p align="center"><sub>Aya is inspired by <a href="https://the-decoder.com/openai-launches-skydive-to-let-chatgpt-control-computers-via-live-video/">OpenAI Skydive</a>. The small island at the top of the screen comes from <a href="https://github.com/Louis-CFM/coucou">Coucou</a> by Louis Raillé (MIT). The optional offline voice is <a href="https://huggingface.co/hexgrad/Kokoro-82M">Kokoro</a>, and speech recognition uses <a href="https://huggingface.co/nvidia/nemotron-speech-streaming-en-0.6b">NVIDIA Nemotron Speech</a>, both through <a href="https://github.com/k2-fsa/sherpa-onnx">sherpa-onnx</a>.</sub></p>

<p align="center"><sub>Claude, Codex, OpenCode, Antigravity, Skydive and the other names and logos belong to their owners. Aya is not made or endorsed by them.</sub></p>

<p align="center"><sub>© 2026 white-box-io. AGPL 3.0. See <a href="THIRD-PARTY-NOTICES.md">the parts made by others</a>.</sub></p>
