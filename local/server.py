"""Loopback-only Qwen inference for the Windows desktop pet."""
import base64
import gc
import io
import json
import os
import re
import select
import socket
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
                  TOKENIZERS_PARALLELISM="false", HF_HUB_DISABLE_PROGRESS_BARS="1")
MODEL = "Qwen3-VL-2B-Instruct"
ROOT = Path(__file__).resolve().parent / "qwen3-vl-2b"
LOCK = threading.Lock()
engine = None
last_used = time.monotonic()

class InputError(ValueError):
    pass

def load_model():
    global engine
    if engine is None:
        import torch
        from transformers import AutoProcessor, Qwen3VLForConditionalGeneration
        if not torch.cuda.is_available(): raise RuntimeError("CUDA unavailable")
        processor = AutoProcessor.from_pretrained(ROOT, local_files_only=True)
        network = Qwen3VLForConditionalGeneration.from_pretrained(
            ROOT, local_files_only=True, dtype=torch.float16, device_map={"":"cuda:0"},
            attn_implementation="sdpa").eval()
        engine = processor, network
    return engine

def prepare(messages):
    from PIL import Image
    turns, images = [], []
    if not isinstance(messages,list) or not messages: raise InputError()
    for turn in messages:
        role, content = turn["role"], turn["content"]
        if role not in ("system","user","assistant"): raise InputError()
        parts = [{"type":"text","text":content}] if isinstance(content,str) else content
        result = []
        for part in parts:
            if part["type"]=="text":
                if not isinstance(part["text"],str): raise InputError()
                result.append({"type":"text","text":part["text"]})
            elif part["type"]=="image_url" and role=="user" and len(images)<1:
                header, data = part["image_url"]["url"].split(",",1)
                if header not in ("data:image/jpeg;base64","data:image/png;base64"): raise InputError()
                with Image.open(io.BytesIO(base64.b64decode(data,validate=True))) as picture:
                    if picture.width*picture.height > 12000000: raise InputError()
                    picture.thumbnail((1024,1024)); images.append(picture.convert("RGB"))
                result.append({"type":"image"})
            else: raise InputError()
        turns.append({"role":role,"content":result})
    return turns, images

def structured_text(answer, reply_prefix):
    start = answer.find("{")
    if start < 0:
        return answer
    decoder = json.JSONDecoder(strict=False)
    try:
        obj, _ = decoder.raw_decode(answer[start:])
    except ValueError:
        if not reply_prefix:
            return answer
        # Qwen sometimes closes a Chinese sentence with ” in place of the JSON
        # delimiter. Only repair a quote at a field boundary in a malformed reply.
        tail = answer[len('{"reply":'):]
        tail = re.sub(r'”(?=\s*(?:}\s*$|,\s*"[^"]+"\s*:))', '"', tail, count=1)
        try:
            obj, _ = decoder.raw_decode('{"reply":'+tail)
        except ValueError:
            try:
                line, _ = decoder.raw_decode(tail)
            except ValueError:
                return answer
            if not isinstance(line,str) or not line.strip():
                return answer
            obj = {"reply":line}
    return json.dumps(obj, ensure_ascii=False) if isinstance(obj,dict) else answer

def generate(payload, disconnected):
    import torch
    from transformers import StoppingCriteria, StoppingCriteriaList
    turns, images = prepare(payload["messages"])
    processor, model = load_model()
    if disconnected(): raise ConnectionError()
    structured = payload.get("response_format",{}).get("type")=="json_object"
    # Only the final chat writer is guaranteed to produce a reply. A tool plan,
    # an optional proactive thought and memory extraction have different envelopes.
    reply_prefix = '{"reply":"' if structured and payload.get("elyms_reply_object") is True else ""
    if structured and turns[0]["role"]=="system":
        turns[0]["content"].append({"type":"text","text":"仅输出要求的一个合法 JSON 对象，不要代码围栏或解释。"})
    def encode():
        prompt=processor.apply_chat_template(turns,tokenize=False,add_generation_prompt=True)
        return processor(text=[prompt+reply_prefix],images=images or None,return_tensors="pt")
    inputs=encode()
    if inputs.input_ids.shape[1]>16000: raise InputError("context")
    inputs=inputs.to(model.device)
    class StopOnDisconnect(StoppingCriteria):
        def __call__(self,input_ids,scores,**unused): return disconnected()
    maximum=max(1,min(int(payload.get("max_tokens",512)),2048))
    # A small penalty helps free-form dialogue leave a joke once it has landed.
    # Tool selection and memory extraction keep their deterministic decoding.
    dialogue = payload.get("elyms_visible_text") is True
    # A thought can return JSON and still be creative prose. Tool plans, memory
    # extraction and grounded tool results keep their deterministic decoding.
    spontaneous = dialogue and payload.get("elyms_spontaneous") is True
    sample = not structured or spontaneous
    decoding = {"repetition_penalty": 1.12} if dialogue else {}
    with torch.inference_mode():
        reply=model.generate(**inputs,max_new_tokens=maximum,do_sample=sample,
              **({"temperature":0.68 if spontaneous else 0.72,"top_p":0.88} if sample else {}), **decoding,
            stopping_criteria=StoppingCriteriaList([StopOnDisconnect()]))
    prompt_len=inputs.input_ids.shape[1]
    answer=(reply_prefix+processor.batch_decode(reply[:,prompt_len:],skip_special_tokens=True)[0]).strip()
    if structured:
        answer=structured_text(answer,reply_prefix)
    return {"choices":[{"message":{"role":"assistant","content":answer},"finish_reason":"stop"}],
        "model":MODEL,"usage":{"prompt_tokens":prompt_len,"completion_tokens":reply.shape[1]-prompt_len,"total_tokens":reply.shape[1]}}

class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def send(self,code,body):
        data=json.dumps(body,ensure_ascii=False).encode("utf-8")
        self.send_response(code);self.send_header("Content-Type","application/json; charset=utf-8")
        self.send_header("Content-Length",str(len(data)));self.end_headers()
        try:self.wfile.write(data)
        except OSError:pass
    def eligible(self):
        return self.headers.get("Host") in ("127.0.0.1:11441","localhost:11441") and not self.headers.get("Origin")
    def do_GET(self):
        if not self.eligible():self.send(403,{});return
        if self.path=="/health":self.send(200,{"service":"elyms-local","model":MODEL,"loaded":engine is not None,"context_version":2})
        elif self.path=="/v1/models":self.send(200,{"object":"list","data":[{"id":MODEL,"object":"model"}]})
        else:self.send(404,{})
    def gone(self):
        try:return bool(select.select([self.connection],[],[],0)[0]) and not self.connection.recv(1,socket.MSG_PEEK)
        except OSError:return True
    def do_POST(self):
        global last_used
        if not self.eligible():self.send(403,{});return
        if self.path!="/v1/chat/completions":self.send(404,{});return
        if self.headers.get_content_type()!="application/json":self.send(415,{});return
        try:
            size=int(self.headers.get("Content-Length","0"))
            if not 0<size<=8000000 or self.headers.get("Transfer-Encoding"):self.send(413,{});return
            self.connection.settimeout(20); payload=json.loads(self.rfile.read(size))
            if payload.get("model")!=MODEL:self.send(404,{});return
            if not LOCK.acquire(timeout=120):self.send(429,{});return
            try:
                if self.gone():return
                answer=generate(payload,self.gone)
            finally:last_used=time.monotonic();LOCK.release()
            self.send(200,answer)
        except (InputError,KeyError,ValueError,TypeError):self.send(400,{"error":"Invalid input"})
        except (BrokenPipeError,ConnectionError):pass
        except Exception as exc:
            print("Local inference:",type(exc).__name__,file=__import__("sys").stderr,flush=True)
            self.send(503,{"error":"Local inference failed"})

def release_idle():
    global engine
    while True:
        time.sleep(10)
        if engine is not None and time.monotonic()-last_used>120 and LOCK.acquire(blocking=False):
            try:
                if time.monotonic()-last_used>120:
                    import torch
                    engine=None;gc.collect();torch.cuda.empty_cache()
            finally:LOCK.release()
if __name__=="__main__":
    threading.Thread(target=release_idle,daemon=True).start()
    ThreadingHTTPServer(("127.0.0.1",11441),Handler).serve_forever()
