"""Exercise the chat launch and check a local image request without opening a browser."""
import _thread
from pathlib import Path
import runpy
import subprocess
import sys
import threading
import time
import os
import urllib.request
import webbrowser
from unsloth_cli import _inference

ROOT = Path(__file__).resolve().parents[1]
done = threading.Event()
marker = ROOT / ".build" / "studio-chat-test.txt"


def report(value):
    with marker.open("a", encoding="utf-8") as file:
        file.write(value + "\n")


def finish():
    done.set()
    _thread.interrupt_main()


def browser(url):
    try:
        assert url == "http://127.0.0.1:8888"
        with urllib.request.urlopen(url,timeout=10) as response:
            assert response.status == 200 and b"<html" in response.read().lower()
        report("Studio UI OK")
        if os.environ.get("SPIELNOTIZ_SPEED") == "1":
            import json
            api=runpy.run_path(str(ROOT/"app"/"Studio.py"))
            backend=api["connect"](api["model_path"](), server_only=True)
            try:
                status=_inference.studio_chat_status() or {}
                report(json.dumps({k:status[k] for k in ("max_seq_length","cache_type_kv","speculative_type","load_mode","is_vision","context_length") if k in status}))
                for n,subject in enumerate(["Transport von Wasser","Lagerverwaltung","Stromversorgung","Förderbänder","Forschung","Handel"]):
                    prompt="Erstelle eine ausführliche Testliste mit 20 unterschiedlichen Szenarien zum Thema "+subject+" in einem Strategiespiel."
                    t=time.perf_counter()
                    stream=backend.stream([_inference.user_turn(prompt)],system_prompt="Antworte auf Deutsch.",
                        temperature=0.1,top_p=None,top_k=None,max_new_tokens=256,repetition_penalty=None,enable_thinking=False)
                    reply=_inference.collect_stream(_inference.raise_on_streamed_error(stream),False)
                    assert reply.strip()
                    report("Text %d %.3f s"%(n,time.perf_counter()-t))
                import io,base64
                from PIL import Image
                image=io.BytesIO()
                with Image.open(ROOT/".build"/"idle.png") as screen:
                    screen.convert("RGB").save(image,format="JPEG")
                data={"system":"Formuliere einen knappen deutschen Issue-Entwurf mit Reproduktion, Ist, Soll und offenen Fragen. Beschreibe auch den Bildbefund. Erfinde keine Details.",
                      "note":"Der Mikrofonpegel bewegt sich beim Sprechen nicht. Ich sehe keine Rückmeldung. Was muss ich prüfen?",
                      "image":base64.b64encode(image.getvalue()).decode()}
                t=time.perf_counter()
                assert api["evaluate"](backend,data)
                report("Image %.3f s"%(time.perf_counter()-t))
                report("Speed test OK")
            except BaseException as e:
                report("Studio test failed "+type(e).__name__)
                raise
            finally:
                backend.close()
            return True
        result = subprocess.run([str(ROOT/".build"/"Suite.exe"),"qwen","studio","server"],
                                cwd=ROOT, timeout=360, capture_output=True)
        if result.returncode:
            report("Studio app test failed " + str(result.returncode))
            for line in result.stdout.decode("utf-8","replace").splitlines():
                if "Exception:" in line and not any(x in line.lower() for x in ("key","password","token","bearer","secret")):
                    report(line[:520])
        else:
            report("Studio app test OK")
    finally:
        finish()
    return True


def watchdog():
    if not done.wait(500):
        report("Timed out")
        finish()


if __name__ == "__main__":
    if _inference.find_studio_server():
        raise SystemExit("Studio already active")
    marker.write_text("Starting local Studio\n", encoding="utf-8")
    webbrowser.open = browser
    threading.Thread(target=watchdog,daemon=True).start()
    sys.argv = ["Studio.py","chat"]
    runpy.run_path(str(ROOT/"app"/"Studio.py"),run_name="__main__")
