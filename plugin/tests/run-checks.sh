#!/usr/bin/env bash
# 플러그인 검사 (AutoCAD 없이 실행): C# 엔진 == Python 엔진, AI 연결(가짜 서버)
# 필요: .NET SDK, Python 3 + ezdxf
set -e
cd "$(dirname "$0")"
ROOT="$(cd ../.. && pwd)"
echo "== 1) C# 엔진 vs Python 엔진 (샘플)"
dotnet build EngineCheck -v q -nologo $NUGETCFG >/dev/null
dotnet EngineCheck/bin/Debug/net8.0/EngineCheck.dll "$ROOT/engine/projects/sample.json" /tmp/aicad_cs_out.json
python3 EngineCheck/compare.py "$ROOT/engine/projects/sample.json" /tmp/aicad_cs_out.json
echo "== 2) AI 연결 (Claude·OpenAI 가짜 서버)"
dotnet build AiCheck -v q -nologo $NUGETCFG >/dev/null
rm -f AiCheck/stop AiCheck/report.json
(cd AiCheck && python3 mock_server.py 18777 &) ; sleep 1
dotnet AiCheck/bin/Debug/net8.0/AiCheck.dll 18777 "$ROOT" || true
touch AiCheck/stop; sleep 1; cat AiCheck/report.json; echo
