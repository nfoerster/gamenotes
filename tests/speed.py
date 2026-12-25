"""Measure a cold model start and repeated local generations using Spielnotiz's profile."""
import base64
import json
import os
from pathlib import Path
import runpy
import sys
import time
from unsloth_cli import _inference as inference

root = Path(__file__).resolve().parents[1]
studio = runpy.run_path(str(root / "app" / "Studio.py"))
os.environ.update(UNSLOTH_STUDIO_URL=studio["BASE"], NO_PROXY="127.0.0.1,localhost,::1",
                  HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1")
if inference.find_studio_server():
    raise SystemExit("Studio is already running. Do not disturb the existing session.")
out = root / ".build" / ("speed-" + time.strftime("%Y%m%d-%H%M%S") + ".jsonl")
def record(**data):
    line = json.dumps(data)
    print(line, flush=True)
    with out.open("a", encoding="utf-8") as log:
        log.write(line + "\n")

if __name__ == "__main__":
    start = time.perf_counter()
    record(profile=studio["LOAD_ARGS"], context=studio["CONTEXT"], started=time.time())
    backend = studio["connect"](studio["model_path"]())
    try:
        record(load_seconds=round(time.perf_counter()-start,3), vision=backend.supports_images)
        prompts = [
            "Schreibe eine Anleitung mit 20 konkreten Schritten, um den Transport von Wasser in einem Aufbauspiel zu testen.",
            "Erstelle eine ausführliche Testliste mit 20 unterschiedlichen Szenarien für eine Lagerverwaltung in einem Strategiespiel.",
            "Formuliere 20 ausführliche Prüfschritte für ein Spiel mit Förderbändern, Verteilern und einer Werkstatt.",
        ]
        for n,prompt in enumerate(prompts,1):
            t0=time.perf_counter()
            first=None
            result=""
            stream=backend.stream([inference.user_turn(prompt)], system_prompt="Antworte auf Deutsch.",
                                  temperature=0.1, top_p=None, top_k=None, max_new_tokens=256,
                                  repetition_penalty=None, enable_thinking=False)
            for part in inference.raise_on_streamed_error(stream):
                if isinstance(part,str) and part.strip():
                    if first is None:
                        first=time.perf_counter()-t0
                    result=part
            if not result:
                raise RuntimeError("empty output")
            record(run=n,elapsed=round(time.perf_counter()-t0,3),first_text=round(first,3),chars=len(result))
        from PIL import Image
        import io
        image=io.BytesIO()
        with Image.open(root/".build"/"idle.png") as screen:
            screen.convert("RGB").save(image,format="JPEG")
        data={"system":"Formuliere einen knappen deutschen Issue-Entwurf mit Reproduktion, Ist, Soll und offenen Fragen. Beschreibe auch den Bildbefund. Erfinde keine Details.",
              "note":"Der Mikrofonpegel bewegt sich beim Sprechen nicht. Ich sehe keine Rückmeldung. Was muss ich prüfen?",
              "image":base64.b64encode(image.getvalue()).decode()}
        t0=time.perf_counter()
        text=studio["evaluate"](backend,data)
        record(image_seconds=round(time.perf_counter()-t0,3),chars=len(text))
        time.sleep(0.5)
    finally:
        backend.close()
