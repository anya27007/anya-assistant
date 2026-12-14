"""Local PCM worker. Input is one JSON request per line, output is length-prefixed PCM16."""
import hashlib
import json
import struct
import sys
from pathlib import Path

import torch


def synthesize(request):
    speaker = request["speaker"]
    text = request["text"]
    if speaker not in ("kseniya", "xenia", "baya") or not 0 < len(text) <= 600:
        raise ValueError()
    with torch.inference_mode():
        audio = model.apply_tts(text=text, speaker=speaker, sample_rate=24000)
    if not 0 < audio.numel() <= 24000 * 120 or not torch.isfinite(audio).all():
        raise ValueError()
    return (audio.clamp(-1, 1) * 32767).short().numpy().tobytes()


# PyTorch packages include Python code. Verify the exact package before importing.
path = Path(sys.argv[1])
with path.open("rb") as stream:
    if hashlib.file_digest(stream, "sha256").hexdigest() != "04cc9b1d08ce38bcaa9d02c488d80d3e6806d17f7eaa7c95982f36a3cbf50b2e":
        raise SystemExit("Unexpected Silero package")
    stream.seek(0)
    torch.set_num_threads(4)
    model = torch.package.PackageImporter(stream).load_pickle("tts_models", "model")

for line in sys.stdin:
    try:
        pcm = synthesize(json.loads(line))
    except Exception:
        pcm = b""
    sys.stdout.buffer.write(struct.pack("<I", len(pcm)))
    sys.stdout.buffer.write(pcm)
    sys.stdout.buffer.flush()
