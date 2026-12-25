"""Use the local Unsloth Studio runtime for either local chat or Spielnotiz."""
import contextlib
import json
import os
from pathlib import Path
import sys
import threading
import time
import webbrowser

HOME = Path(__file__).resolve().parent
NAME = "Qwen4-35B-A3B-UD-Q3_K_XL-00001-of-00002.gguf"
BASE = "http://127.0.0.1:8888"
CONTEXT = 131072
EXTRA = ["--flash-attn", "on", "--moe-cache-mib", "8192",
         "--moe-cache-cpu-share", "0", "--cache-ram", "0"]
LOAD_ARGS = ["--load-mode", "mmap", "--cache-type-k", "q4_0",
             "--cache-type-v", "q4_0", *EXTRA]


def model_path():
    for parent in (HOME, HOME.parent):
        path = parent / "Unsloth" / "Qwen4-35B-A3B-GGUF" / NAME
        if all(f.is_file() for f in (path, path.with_name(NAME.replace("00001", "00002")),
                                     path.with_name("mmproj-F16.gguf"))):
            return path
    raise FileNotFoundError("Qwen 4 UD-Q3_K_XL oder mmproj-F16.gguf fehlt im Ordner Unsloth.")


def send(**result):
    print("SPIELNOTIZ " + json.dumps(result, ensure_ascii=True), file=sys.__stdout__, flush=True)


def connect(model, server_only=False):
    from unsloth_cli import _inference as inference
    inference.configure_quiet_logging()
    options = dict(hf_token=None, max_seq_length=CONTEXT, load_in_4bit=True,
                   speculative_type="mtp", llama_extra_args=list(LOAD_ARGS))
    # A running Studio owns its loaded model. Otherwise load one private backend per batch.
    if inference.find_studio_server(timeout=3):
        status = inference.studio_chat_status() or {}
        if status.get("loading") or status.get("load_in_flight"):
            raise RuntimeError("Studio lädt noch. Bitte nach dem Laden erneut versuchen.")
        active = inference.chat_resident_key(status)
        if active:
            if not inference.HttpChatBackend(BASE, "")._serves(str(model), status):
                raise RuntimeError("Ein anderes Modell ist in Studio aktiv. Bitte dort zuerst entladen.")
            mode = dict(expected_resident=active, attach_native=not status.get("model_identifier"))
            # Studio's load endpoint can restart a warm server even for identical
            # settings. Use its chat client directly for an already resident model.
            if (status.get("model_identifier") and status.get("context_length") == CONTEXT
                    and status.get("speculative_type") == "mtp"):
                if not inference.is_loopback_url(BASE) or not inference.verify_studio_identity(BASE):
                    raise RuntimeError("Lokale Studio-Instanz nicht bestätigt.")
                session = inference._studio_token()
                if not session:
                    raise RuntimeError("Die lokale Studio-Anmeldung ist nicht verfügbar.")
                client = inference.HttpChatBackend(BASE, session)
                if inference.chat_resident_key(client._picker_status() or {}) != active:
                    raise RuntimeError("Das geladene Modell wurde zwischenzeitlich gewechselt.")
                client._model_id = status["model_identifier"]
                client.supports_images = bool(status.get("is_vision"))
                serving = client._serving(client._model_id)
                if serving:
                    client._watched = (client._model_id, serving)
                return client
        else:
            mode = dict(require_idle=True)
        try:
            backend = inference.connect_studio_server(str(model), **mode, **options)
        except (SystemExit, Exception) as exc:
            raise RuntimeError("Studio konnte Qwen 4 nicht laden. Bitte den Modellstatus in Studio prüfen oder Studio schließen.") from exc
    else:
        backend = None
    if backend is None and server_only:
        raise RuntimeError("Studio ist noch nicht bereit.")
    if backend is None:
        backend = inference.load_chat_backend(str(model), **options)
    return backend


def evaluate(backend, data):
    from unsloth_cli import _inference as inference
    images = []
    if data["image"]:
        if not backend.supports_images:
            raise RuntimeError("Das Bildmodul konnte nicht geladen werden.")
        images.append({"type": "image_url", "image_url": {"url": "data:image/jpeg;base64," + data["image"]}})
    stream = backend.stream(
        [inference.user_turn(data["note"], images)], system_prompt=data["system"],
        temperature=0.1, top_p=None, top_k=None, max_new_tokens=750,
        repetition_penalty=None, enable_thinking=False,
    )
    text = inference.collect_stream(inference.raise_on_streamed_error(stream), False).strip()
    if not text or getattr(backend, "reply_hit_token_limit", False):
        raise RuntimeError("Kein vollständiger Entwurf von Unsloth Studio.")
    return text


def bridge():
    # Keep model output and any progress logs separate from the JSON protocol.
    with contextlib.redirect_stdout(sys.stderr):
        backend = None
        try:
            for line in sys.stdin:
                data = json.loads(line)
                if backend is None:
                    backend = connect(model_path())
                send(text=evaluate(backend, data))
        except (Exception, SystemExit) as exc:
            send(error=f"{type(exc).__name__} · {str(exc)[:460]}")
            sys.exit(1)
        finally:
            if backend is not None:
                backend.close()


def chat():
    from unsloth_cli import _inference as inference
    model = model_path()
    def open_ready():
        for _ in range(150):
            if inference.find_studio_server(timeout=1):
                if not inference.verify_studio_identity(BASE):
                    print("Die Identität des lokalen Studio-Servers konnte nicht bestätigt werden.")
                    return
                try:
                    print("Qwen 4 wird geladen …")
                    connect(model, server_only=True).close()
                    print("Qwen 4 ist bereit.")
                except (Exception, SystemExit):
                    print("Bitte Qwen 4 im Modellmenü unter den lokalen Dateien wählen.")
                webbrowser.open(BASE)
                return
            time.sleep(1)

    if inference.find_studio_server(timeout=1):
        open_ready()
        return
    threading.Thread(target=open_ready, daemon=True).start()
    print("Unsloth Studio startet lokal. Dieses Fenster beim Chatten offen lassen.")
    print("Browseradresse " + BASE + "   |   Beenden mit Strg+C")
    from unsloth_cli import app
    sys.argv = ["unsloth", "studio", "--models-dir", str(model.parent),
                "--host", "127.0.0.1", "--port", "8888", "--parallel", "1",
                "--disable-tools", "--no-cloudflare"]
    app()


if __name__ == "__main__":
    os.environ["UNSLOTH_STUDIO_URL"] = BASE
    os.environ["NO_PROXY"] = "127.0.0.1,localhost,::1"
    os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
    if sys.argv[1:] == ["chat"]:
        chat()
    else:
        os.environ["HF_HUB_OFFLINE"] = "1"
        bridge()
