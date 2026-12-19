# Third-party notices

The following licenses apply to their respective components.

- **Tinglan desktop control** adapts the MIT-licensed Windows driver from [native.js](https://github.com/zejazefugob456-ctrl/lingyu/blob/0e61ce1aa838db97dd94ea192d9c14a3d5a05ba4/app/native.js), a subset of Chinese shortcuts from [commands.js](https://github.com/zejazefugob456-ctrl/lingyu/blob/0e61ce1aa838db97dd94ea192d9c14a3d5a05ba4/app/commands.js) and the [action cache](https://github.com/zejazefugob456-ctrl/lingyu/blob/0e61ce1aa838db97dd94ea192d9c14a3d5a05ba4/app/lingyu/action-cache.js) from Lingyu 1.2.3. Tinglan adds local frame sampling, target checks, batched input and application-scoped memory. Both MIT notices below apply.
- **Koffi 3.5.0** by Niels Martignène. The Windows x64 runtime includes the prebuilt native module. [Project](https://koffi.dev/) · [MIT license](licenses/Koffi-MIT.txt).

- **Lingyu 1.2.3 / Opensky 0.9.1**. `LingyuServer.cjs` adapts the Server transport, thread setup and streamed response handling from [Lingyu app/codex.js at 0e61ce1](https://github.com/zejazefugob456-ctrl/lingyu/blob/0e61ce1aa838db97dd94ea192d9c14a3d5a05ba4/app/codex.js), derived from [Opensky app/codex.js at f381708](https://github.com/saadkamal/opensky/blob/f381708903082ff802ca7e0c8e83c18388d73153/app/codex.js). Tinglan supplies its own WPF client, per-question context and image capture. The desktop tool is omitted. Copyright (c) 2026 Lingyu Contributors, Saad Kamal and Opensky contributors. [Lingyu MIT license](licenses/Lingyu-MIT.txt) and [Opensky MIT license](licenses/Opensky-MIT.txt).

- **SenseVoiceSmall / WSYue-ASR** by FunAudioLLM (Alibaba Group) and ASLP-lab. The quantized ONNX model and vocabulary are from the [sherpa-onnx 2025-09-09 conversion](https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2025-09-09), based on [ASLP-lab/WSYue-ASR, sensevoice_small_yue](https://huggingface.co/ASLP-lab/WSYue-ASR/tree/main/sensevoice_small_yue) and [FunAudioLLM/SenseVoiceSmall](https://huggingface.co/FunAudioLLM/SenseVoiceSmall). See [Apache 2.0](licenses/sherpa-onnx.txt) and the [FunASR model agreement](licenses/FunASR-MODEL-LICENSE.txt). Model provided for reference and learning.
- **sherpa-onnx 2.0.4**, The Next-gen Kaldi development team, copyright 2019–2023 Xiaomi Corporation. [Project](https://github.com/k2-fsa/sherpa-onnx) · [Apache 2.0](licenses/sherpa-onnx.txt).
- **ONNX Runtime 1.28.2**, copyright Microsoft Corporation. [Project](https://github.com/microsoft/onnxruntime) · [MIT license](licenses/ONNX-Runtime.txt) · [Third-party notices](licenses/ONNX-Runtime-ThirdPartyNotices.txt).

Windows, .NET Framework, Windows Speech, Node.js and Codex CLI are provided separately. No Codex account information or authentication data is included.
