# Third-party notices

Aya is under the GNU AGPL 3.0 (see `LICENSE` and `NOTICE`). The parts below are made by others and keep
their own licenses.

## Idea

- **[Coucou](https://github.com/Louis-CFM/coucou)** by Louis Raillé, MIT. The island at the top of the
  screen comes from there. License text: `app/LICENSE-coucou-MIT`.

## Libraries

| Library | License |
|---|---|
| [Tauri](https://github.com/tauri-apps/tauri) and its Rust packages (see `app/src-tauri/Cargo.lock`) | MIT or Apache 2.0 |
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) | Apache 2.0 |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | MIT |
| [NAudio](https://github.com/naudio/NAudio) | MIT |
| [FlaUI](https://github.com/FlaUI/FlaUI) | MIT |
| [Jint](https://github.com/sebastienros/jint) | BSD 2-Clause |

## Fonts and logos

- **Inter** and **Geist Mono**, SIL Open Font License 1.1. License texts: `app/dist/fonts/`.
- The logo files of the AI and voice services come from [Lobe Icons](https://github.com/lobehub/lobe-icons), MIT.
  The logos and names are trademarks of their owners. Aya is not made or endorsed by them.

## Models

The models are not in this repository. They are downloaded separately.

- **[Nemotron Speech Streaming 0.6B](https://huggingface.co/nvidia/nemotron-speech-streaming-en-0.6b)**, for
  speech recognition. Licensed by NVIDIA Corporation under the
  [NVIDIA Open Model License](https://www.nvidia.com/en-us/agreements/enterprise-software/nvidia-open-model-license/).
- **[Kokoro 82M](https://huggingface.co/hexgrad/Kokoro-82M)**, the optional offline voice. Apache 2.0.
