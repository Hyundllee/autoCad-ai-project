# Claude Messages API / OpenAI Responses API 흉내 서버: 요청 형식을 검사하고 정해진 순서로 응답
import json, sys
from http.server import BaseHTTPRequestHandler, HTTPServer
LOG=[]; problems=[]
def check(cond,msg):
    if not cond: problems.append(msg)
class H(BaseHTTPRequestHandler):
    def log_message(self,*a): pass
    def send(self,code,obj):
        b=json.dumps(obj,ensure_ascii=False).encode(); self.send_response(code); self.send_header("Content-Type","application/json"); self.send_header("Content-Length",str(len(b))); self.end_headers(); self.wfile.write(b)
    def do_POST(self):
        body=json.loads(self.rfile.read(int(self.headers["Content-Length"])).decode("utf-8"))
        LOG.append((self.path,body))
        if self.path=="/v1/messages": return self.claude(body)
        if self.path=="/v1/responses": return self.openai(body)
        self.send(404,{"error":{"message":"no"}})
    def claude(self,b):
        if self.headers.get("x-api-key")=="bad": return self.send(401,{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}})
        check(self.headers.get("anthropic-version")=="2023-06-01","anthropic-version 헤더")
        check(b["model"]=="claude-test" and b["max_tokens"]>0,"claude 기본 필드")
        check(all({"name","description","input_schema"}<=set(t) for t in b["tools"]),"claude tools 형식")
        check(isinstance(b["system"],list) and b["system"][0].get("cache_control")=={"type":"ephemeral","ttl":"1h"},"고정 안내문에 1시간 캐시 표시")
        check(len(b["system"])==2 and "지금 도면" in b["system"][1]["text"] and "cache_control" not in b["system"][1],"가구 목록은 캐시 안 하는 두 번째 블록")
        check(b["tools"][-1].get("cache_control")=={"type":"ephemeral","ttl":"1h"} and all("cache_control" not in t for t in b["tools"][:-1]),"마지막 도구에만 1시간 캐시 표시")
        check(b["max_tokens"]<=1024,"답 길이 한도")
        lc=b["messages"][-1]["content"]; check(isinstance(lc,list) and lc[-1].get("cache_control")=={"type":"ephemeral"},"마지막 메시지에 5분 캐시 표시 (1시간 표시들 뒤)")
        check(sum(1 for t in b["tools"] if "cache_control" in t)+1+1<=4,"캐시 표시 4곳 이하")
        msgs=b["messages"]; check(msgs[0]["role"]=="user","첫 메시지는 user")
        for a,c in zip(msgs,msgs[1:]): check(a["role"]!=c["role"],"claude 역할이 번갈아 나와야 함")
        n=sum(1 for m in msgs if m["role"]=="assistant")
        if n==0: return self.send(200,{"content":[{"type":"text","text":"확인해 볼게요."},{"type":"tool_use","id":"tu_1","name":"list_furniture","input":{}}],"stop_reason":"tool_use","usage":{"input_tokens":100,"output_tokens":10,"cache_creation_input_tokens":3000,"cache_read_input_tokens":0}})
        last=msgs[-1]; check(last["role"]=="user" and last["content"][0]["type"]=="tool_result","도구 결과는 user의 tool_result")
        if n==1:
            check(last["content"][0]["tool_use_id"]=="tu_1","tool_use_id 짝")
            return self.send(200,{"content":[{"type":"tool_use","id":"tu_2","name":"add_hinged_wardrobe","input":{"id":"안방장","wall_w":2400,"wall_h":2300,"depth":600,"cabinets":2}},
                                             {"type":"tool_use","id":"tu_3","name":"update_furniture","input":{"id":"가구2","changes":{"shelves_per_section":4}}}],"stop_reason":"tool_use","usage":{"input_tokens":200,"output_tokens":20,"cache_creation_input_tokens":500,"cache_read_input_tokens":3000}})
        if n==2:
            check(len(last["content"])==2 and [c["tool_use_id"] for c in last["content"]]==["tu_2","tu_3"],"연속 도구 결과는 한 user 메시지에")
            r=json.loads(last["content"][0]["content"]); check(r.get("ok") is True,"add 성공 결과")
            return self.send(200,{"content":[{"type":"tool_use","id":"tu_4","name":"update_furniture","input":{"id":"안방장","changes":{"wall_w":100}}}],"stop_reason":"tool_use"})
        if n==3:
            r=json.loads(last["content"][0]["content"]); check(r.get("ok") is False and "400mm" in r["errors"][0],"잘못된 값은 ok:false + 한글 오류")
            return self.send(200,{"content":[{"type":"text","text":"안방장(2통)을 추가하고 가구2 선반을 4개로 바꿨어요."}],"stop_reason":"end_turn"})
    def openai(self,b):
        if self.headers.get("Authorization")=="Bearer bad": return self.send(401,{"error":{"message":"Incorrect API key provided","type":"invalid_request_error"}})
        check(b["model"]=="gpt-test" and isinstance(b["instructions"],str),"openai 기본 필드")
        ins=b["instructions"]; check(ins.index("작도 규칙") < ins.index("지금 도면"),"OpenAI: 고정 안내문이 앞, 가구 목록이 뒤 (자동 캐싱)")
        check(all(t["type"]=="function" and {"name","description","parameters"}<=set(t) for t in b["tools"]),"openai tools 형식 (Responses)")
        inp=b["input"]; calls=[i for i in inp if i.get("type")=="function_call"]; outs=[i for i in inp if i.get("type")=="function_call_output"]
        check({c["call_id"] for c in calls}=={o["call_id"] for o in outs},"function_call / output call_id 짝")
        check(all(isinstance(c["arguments"],str) for c in calls),"arguments는 JSON 문자열")
        if not calls: return self.send(200,{"status":"completed","output":[{"type":"function_call","id":"fc_1","call_id":"call_1","name":"remove_furniture","arguments":json.dumps({"id":"가구1"},ensure_ascii=False)}],"usage":{"input_tokens":5000,"output_tokens":5,"input_tokens_details":{"cached_tokens":4000}}})
        if len(calls)==1: return self.send(200,{"status":"completed","output":[{"type":"reasoning","id":"rs_1","summary":[]},{"type":"message","role":"assistant","content":[{"type":"output_text","text":"가구1을 지웠어요."}]}]})
srv=HTTPServer(("127.0.0.1",int(sys.argv[1])),H)
import threading; t=threading.Thread(target=srv.serve_forever,daemon=True); t.start()
import time
while True:
    time.sleep(0.2)
    try: open("stop").close(); break
    except FileNotFoundError: pass
json.dump({"problems":problems,"requests":len(LOG),"sizes":[(p,len(json.dumps(b,ensure_ascii=False))) for p,b in LOG]},open("report.json","w"),ensure_ascii=False)
srv.shutdown()
