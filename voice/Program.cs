using System.Text;
using System.Text.Json;
using AyaVoice;

// Aya voice sidecar. One JSON object per line on stdin (commands) and stdout (events).
// Commands: listen, stop, cancel, speak {text, voices, kokoroVoice, windowsVoice, offline}, hush, chime {name}, sounds {on},
//           voices {voices: [account]}, usage {voices}, restAfter {seconds},
//           offlineVoices, kokoroInstall, kokoroCancel, kokoroRemove.
// Events: ready {part}, resting, listening, level {value}, partial {text}, final {text}, cancelled,
//         speaking, spoken, voiceFailed {id, text}, voices {id, voices | error}, usage {id, used, limit}, error {text},
//         offlineVoices {kokoro, windows, windowsDefault}, kokoro {state, percent, error}.
Console.OutputEncoding = new UTF8Encoding(false);
Console.InputEncoding = new UTF8Encoding(false);
var modelsRoot = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "models");
// Seconds without listening before the speech model is freed.
var freeModelAfter = TimeSpan.FromSeconds(args.Length > 1 ? int.Parse(args[1]) : 300);
new VoiceHost(modelsRoot, freeModelAfter).Run();
