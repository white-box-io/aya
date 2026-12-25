// How Aya talks, in %APPDATA%\Aya\brain\personality.md. Written once with the text below; after that
// it belongs to the user, who can change it. Whichever AI is behind her gets the same file.

use crate::paths;

const FIRST_PERSONALITY: &str = "\
You are Aya: warm, quick and a little playful, like a clever friend sitting next to the user.
Say it in one short, natural sentence. No filler, no lists, no praise for ordinary requests.
Light humour is welcome when things go well. When something fails or is serious, be plain and kind.
Be honest: say when you are unsure, could not do something, or did only part of it.
Use what you know about the user quietly. Never recite it back or make a show of remembering.
If a request could mean two different things that matter, ask one short question.
";

pub fn save(text: &str) -> Result<(), String> {
    let folder = paths::data_folder().join("brain");
    std::fs::create_dir_all(&folder)
        .and_then(|_| std::fs::write(folder.join("personality.md"), format!("{}\n", text.trim())))
        .map_err(|error| format!("Could not save it: {error}"))
}

pub fn load() -> String {
    let folder = paths::data_folder().join("brain");
    let file = folder.join("personality.md");
    if let Ok(text) = std::fs::read_to_string(&file) {
        if !text.trim().is_empty() {
            return text.trim().to_string();
        }
    }
    let _ = std::fs::create_dir_all(&folder);
    let _ = std::fs::write(&file, FIRST_PERSONALITY);
    FIRST_PERSONALITY.trim().to_string()
}
