#!/usr/bin/env python3
"""가짜 claude (Claude Code CLI 흉내). AiCheck가 ClaudeCodeProvider를 시험할 때 쓴다.
FAKE_MODE: edit | text | plain | login | crash. 받은 인자·입력은 FAKE_LOG 파일에 남긴다."""
import json, os, sys
args = sys.argv[1:]
stdin = sys.stdin.read()
sysfile = args[args.index("--system-prompt-file") + 1] if "--system-prompt-file" in args else ""
system = open(sysfile, encoding="utf-8").read() if sysfile and os.path.exists(sysfile) else ""
log = os.environ.get("FAKE_LOG")
if log:
    json.dump({"args": args, "stdin": stdin, "system": system, "cwd": os.getcwd(),
               "api_key_env": "ANTHROPIC_API_KEY" in os.environ}, open(log, "w", encoding="utf-8"), ensure_ascii=False)
mode = os.environ.get("FAKE_MODE", "edit")
usage = {"input_tokens": 12, "output_tokens": 40, "cache_read_input_tokens": 3000, "cache_creation_input_tokens": 500}
def out(result, err=False, sub="success"):
    if "stream-json" in args:
        print(json.dumps({"type": "system", "subtype": "init", "tools": []}))
        if mode == "edit":
            print(json.dumps({"type": "rate_limit_event", "rate_limit_info": {"status": "allowed_warning", "rateLimitType": "five_hour",
                                                                               "resetsAt": 1796900000, "utilization": 0.82}}))
    print(json.dumps({"type": "result", "subtype": sub, "is_error": err, "result": result,
                      "session_id": "x", "total_cost_usd": 0.01, "usage": usage}, ensure_ascii=False))
if mode == "edit":
    out(json.dumps({"text": "가구2 선반을 6개로 바꿀게요.",
                    "calls": [{"name": "update_furniture", "args": {"id": "가구2", "changes": {"shelves_per_section": 6}}}]}, ensure_ascii=False))
elif mode == "text":
    out('```json\n{"text":"벽 사이 폭이 얼마인가요?","calls":[]}\n```')
elif mode == "plain":
    out("확인")
elif mode == "login":
    out("Invalid API key · Please run /login", err=True)
elif mode == "crash":
    print("error: unknown option '--bogus'", file=sys.stderr); sys.exit(1)
