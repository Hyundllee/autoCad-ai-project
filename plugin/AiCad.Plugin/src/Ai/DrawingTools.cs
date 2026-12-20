using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AiCad.Engine;

namespace AiCad.Ai
{
    /// <summary>
    /// AI가 쓰는 도구. AI는 가구 사양(값)만 정하고, 치수·좌표 계산은 항상 도면 엔진이 한다.
    /// 바꾸는 도구는 복사본에 먼저 적용해서 검사하고, 통과했을 때만 실제 가구 목록과 도면에 반영한다.
    /// </summary>
    /// <summary>도면에서 고른 AI 가구 하나: id, 고른 부분 이름들, 고른 객체 수</summary>
    public sealed class Picked
    {
        public string Id;
        public List<string> Parts = new List<string>();
        public int Count;

        public const int MaxParts = 15;

        /// <summary>AI에게 보낼 한 줄 (부분이 많으면 줄임)</summary>
        public string Describe()
        {
            if (Parts.Count == 0) return $"{Id}: 가구 전체(부분 정보 없음 — AIREDRAW로 다시 그리면 생김)";
            var shown = Parts.Take(MaxParts).ToList();
            string more = Parts.Count > MaxParts ? $" 외 {Parts.Count - MaxParts}곳" : "";
            return $"{Id}: " + string.Join(" / ", shown) + more;
        }
    }

    public sealed class DrawingTools
    {
        public Project Project;
        public Rules Rules;
        /// <summary>사용자가 기억하라고 한 규칙·기호 (memory.json)</summary>
        public UserMemory Memory;
        /// <summary>기억이 바뀐 뒤 규칙을 다시 읽는 방법 (플러그인: 규칙 파일 + 기억)</summary>
        public Func<Rules> ReloadRules;
        /// <summary>도면에서 선택한 선들을 모양으로 (AI 가구가 아닌 것 포함). 없으면 null.</summary>
        public Func<Shape> CaptureShape;
        /// <summary>기억 파일을 다시 읽는 방법 (다른 도면에서 바꿨을 수 있음). 시험에서는 그대로.</summary>
        public Func<UserMemory> LoadMemory;
        /// <summary>새 도면 파일 만들기 (이름, 옮길 가구, 덮어쓰기) → 저장한 경로. 실패하면 InvalidOperationException(한글).</summary>
        public Func<string, Project, bool, string> CreateDrawing;
        /// <summary>요청이 다 끝난 뒤 할 일 (예: 새 도면 열기). 패널이 실행하고 비운다.</summary>
        public Action AfterRun;
        /// <summary>가구 목록이 바뀌었을 때 도면을 다시 그리는 콜백 (AutoCAD에서는 Drawer로 그림)</summary>
        public Action<Project, BuildResult> OnChanged;
        /// <summary>도면에서 사용자가 선택한 AI 가구와 부분들 (없으면 null)</summary>
        public Func<List<Picked>> GetSelection;
        /// <summary>사용자가 말로 '여기'라고 가리킨 곳 (마우스 위치의 객체). 요청 하나 동안만 쓴다.</summary>
        public string Pointer;

        public DrawingTools(Project project, Rules rules, UserMemory memory = null)
        {
            Project = project;
            Rules = rules;
            Memory = memory ?? new UserMemory();
            ReloadRules = () => { var r = Rules.Default(); Memory.ApplyTo(r); return r; };
            LoadMemory = () => Memory;
        }

        // ---------------- 도구 정의 ----------------
        public List<ToolDef> Definitions()
        {
            var defs = new List<ToolDef>
            {
                new ToolDef
                {
                    Name = "list_furniture",
                    Description = "가구 목록과 계산 결과를 다시 읽는다. 사용자가 도면을 직접 바꿨을 때만.",
                    Schema = Obj(new Dictionary<string, object>(), new List<object>()),
                },
            };
            foreach (var ft in FurnitureTypes.All.Values)
            {
                defs.Add(new ToolDef
                {
                    Name = "add_" + ft.TypeName,
                    Description = $"{ft.Label} 추가. {ft.Description}",
                    Schema = Schema.FurnitureSchema(ft),
                });
            }
            defs.Add(new ToolDef
            {
                Name = "update_furniture",
                Description = "가구 일부 수정. changes에 바꿀 항목만 (add_ 도구 입력과 같은 이름). 선택 항목 삭제는 null. type은 못 바꿈.",
                Schema = Obj(new Dictionary<string, object>
                {
                    { "id", Str("바꿀 가구의 id") },
                    { "changes", new Dictionary<string, object> { { "type", "object" }, { "description", "예: {\"shelves_per_section\": 4}" } } },
                }, new List<object> { "id", "changes" }),
            });
            defs.Add(new ToolDef
            {
                Name = "copy_furniture",
                Description = "가구 복사 (같은 사양으로 새 id). changes로 다른 점만 바꿀 수 있음 (예: 폭만 다른 같은 장). 새 가구는 맨 아래에 그려짐.",
                Schema = Obj(new Dictionary<string, object>
                {
                    { "id", Str("복사할 가구 id") }, { "new_id", Str("새 가구 이름") },
                    { "changes", new Dictionary<string, object> { { "type", "object" }, { "description", "바꿀 항목 (update_furniture와 같음), 없으면 그대로" } } },
                }, new List<object> { "id", "new_id" }),
            });
            defs.Add(new ToolDef
            {
                Name = "set_drawing_info",
                Description = "도면 정보 (현장명·고객·작성자·날짜·축척·메모)를 정한다 → 첫 가구 위에 한 줄로 표시. 빈 문자열이면 지움.",
                Schema = Obj(Project.InfoLabels.ToDictionary(kv => kv.Key, kv => (object)Str(kv.Value)), new List<object>()),
            });
            defs.Add(new ToolDef
            {
                Name = "remove_furniture",
                Description = "가구 삭제. 사용자가 분명히 원할 때만.",
                Schema = Obj(new Dictionary<string, object> { { "id", Str("지울 가구의 id") } }, new List<object> { "id" }),
            });
            defs.Add(new ToolDef
            {
                Name = "get_cutlist",
                Description = "재단표(판재·철물). id 없으면 전체.",
                Schema = Obj(new Dictionary<string, object> { { "id", Str("가구 id (없으면 전체)") } }, new List<object>()),
            });
            defs.Add(new ToolDef
            {
                Name = "get_selection",
                Description = "도면에서 지금 선택된 가구 id와 부분(몇 번 통, 도어 n, 하부장 선반 n, 측판 등). 안내문의 '지금 선택'이 없거나 오래됐을 때만.",
                Schema = Obj(new Dictionary<string, object>(), new List<object>()),
            });
            defs.Add(new ToolDef
            {
                Name = "new_drawing",
                Description = "새 도면(DWG 파일)을 만들어 연다. 지금 도면과 같은 폴더에 저장. copy_ids의 가구는 새 도면으로 복사해서 그린다. 같은 이름 파일이 있으면 실패하므로 사용자에게 물어본 뒤 overwrite:true.",
                Schema = Obj(new Dictionary<string, object>
                {
                    { "name", Str("파일 이름 (예: Drawing2, 안방 붙박이장). .dwg는 붙이지 않아도 됨") },
                    { "copy_ids", new Dictionary<string, object> { { "type", "array" }, { "items", new Dictionary<string, object> { { "type", "string" } } }, { "description", "새 도면으로 복사할 가구 id (없으면 빈 도면)" } } },
                    { "overwrite", new Dictionary<string, object> { { "type", "boolean" }, { "description", "같은 이름 파일을 덮어쓸지 (사용자가 허락했을 때만 true)" } } },
                }, new List<object> { "name" }),
            });
            var nums = Rules.AdjustableNumbers();
            defs.Add(new ToolDef
            {
                Name = "set_rule",
                Description = "작도 규칙 값 바꾸기 → 모든 가구를 바로 다시 그린다 (다음 대화·다른 도면에도 계속 적용, 기억 목록에 남음). " +
                              "사용자가 도면 그리는 방식을 바꿔 달라고 하면(예: 도어 폭을 0/5단위로, 내부도 마감재를 바닥까지) '못 한다'고 하지 말고 이것을 쓴다. 주요 규칙: " +
                              string.Join(" / ", Rules.Help.Where(kv => nums.ContainsKey(kv.Key))
                                                           .Select(kv => $"{kv.Key}={Num(nums[kv.Key])}: {kv.Value}")),
                Schema = Obj(new Dictionary<string, object>
                {
                    { "rule", Str("바꿀 규칙 경로 (위 목록 또는 remember 도구 설명의 목록)") },
                    { "value", new Dictionary<string, object> { { "type", "number" }, { "description", "새 값" } } },
                    { "text", Str("기억 목록에 남길 한 줄 (예: 도어·통 폭은 0 또는 5단위로). 없으면 자동") },
                }, new List<object> { "rule", "value" }),
            });
            defs.Add(new ToolDef
            {
                Name = "remember",
                Description = "사용자가 '기억해', '앞으로 항상'이라고 한 규칙을 저장 (다음 대화·다른 도면에도 적용). " +
                              "작도 규칙 숫자를 바꾸는 것이면 rule·value도 넣는다 (set_rule과 같음). 바꿀 수 있는 규칙(지금 값): " +
                              string.Join(", ", nums.Select(kv => $"{kv.Key}={Num(kv.Value)}")) +
                              ". 가구 사양 기본값(예: 서랍 높이 250)은 rule 없이 text만 (다음부터 그 값으로 넣는다).",
                Schema = Obj(new Dictionary<string, object>
                {
                    { "text", Str("기억할 내용 한 줄 (예: 손잡이 센터는 바닥에서 1000)") },
                    { "rule", Str("바꿀 작도 규칙 경로 (위 목록에서), 없으면 생략") },
                    { "value", new Dictionary<string, object> { { "type", "number" }, { "description", "rule의 새 값 (mm)" } } },
                }, new List<object> { "text" }),
            });
            defs.Add(new ToolDef
            {
                Name = "forget",
                Description = "기억한 규칙을 지운다 (안내문의 '기억하라고 한 것' 번호).",
                Schema = Obj(new Dictionary<string, object> { { "number", new Dictionary<string, object> { { "type", "integer" }, { "description", "지울 번호 (1부터)" } } } },
                             new List<object> { "number" }),
            });
            defs.Add(new ToolDef
            {
                Name = "save_symbol",
                Description = "사용자가 도면에서 직접 그려 선택한 선들을 내 기호로 저장 (예: '이 셔츠 기억해'). 다음부터 그 모양으로 그린다. 종류: " +
                              string.Join(", ", UserMemory.ShapeKinds.Select(kv => $"{kv.Key}={kv.Value}")),
                Schema = Obj(new Dictionary<string, object>
                {
                    { "kind", new Dictionary<string, object> { { "type", "string" }, { "enum", UserMemory.ShapeKinds.Keys.Cast<object>().ToList() } } },
                    { "label", Str("모양 이름 (예: 셔츠, 코트)") },
                }, new List<object> { "kind" }),
            });
            defs.Add(new ToolDef
            {
                Name = "reset_symbol",
                Description = "저장한 내 기호를 지우고 기본 모양으로 되돌린다.",
                Schema = Obj(new Dictionary<string, object>
                {
                    { "kind", new Dictionary<string, object> { { "type", "string" }, { "enum", UserMemory.ShapeKinds.Keys.Cast<object>().ToList() } } },
                }, new List<object> { "kind" }),
            });
            return defs;
        }

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static Dictionary<string, object> Obj(Dictionary<string, object> props, List<object> req)
            => new Dictionary<string, object> { { "type", "object" }, { "properties", props }, { "required", req } };

        private static Dictionary<string, object> Str(string desc)
            => new Dictionary<string, object> { { "type", "string" }, { "description", desc } };

        // ---------------- 실행 ----------------
        public string Execute(ToolCall call, out bool changed)
        {
            changed = false;
            try
            {
                switch (call.Name)
                {
                    case "list_furniture": return ListFurniture();
                    case "update_furniture": return Update(call.Args, out changed);
                    case "remove_furniture": return Remove(call.Args, out changed);
                    case "copy_furniture": return Copy(call.Args, out changed);
                    case "set_drawing_info": return SetInfo(call.Args, out changed);
                    case "get_cutlist": return Cutlist(call.Args);
                    case "get_selection": return Selection();
                    case "new_drawing": return NewDrawing(call.Args);
                    case "remember": return Remember(call.Args, out changed);
                    case "set_rule": return SetRule(call.Args, out changed);
                    case "forget": return Forget(call.Args, out changed);
                    case "save_symbol": return SaveSymbol(call.Args, out changed);
                    case "reset_symbol": return ResetSymbol(call.Args, out changed);
                }
                if (call.Name.StartsWith("add_", StringComparison.Ordinal) && FurnitureTypes.All.ContainsKey(call.Name.Substring(4)))
                    return Add(call.Name.Substring(4), call.Args, out changed);
                return Fail($"알 수 없는 도구: {call.Name}");
            }
            catch (SpecError e) { return Fail(e.Errors.ToArray()); }
            catch (Exception e) when (!(e is OutOfMemoryException)) { return Fail("도구 실행 중 오류: " + e.Message); }
        }

        private static string Ok(Dictionary<string, object> d) { d["ok"] = true; return MiniJson.Serialize(d); }
        private static string Fail(params string[] errors)
            => MiniJson.Serialize(new Dictionary<string, object> { { "ok", false }, { "errors", errors.Cast<object>().ToList() },
                                                                   { "note", "도면과 가구 목록은 바뀌지 않았습니다. 값을 고쳐서 다시 시도하거나 사용자에게 물어보세요." } });

        private static string IdOf(Dictionary<string, object> args)
            => args.TryGetValue("id", out object v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : "";

        public string ListFurniture()
        {
            var items = new List<object>();
            BuildResult br = null; List<string> errors = null;
            try { br = Project.Build(Rules); } catch (SpecError e) { errors = e.Errors; }
            for (int i = 0; i < Project.Furniture.Count; i++)
            {
                var spec = Project.Furniture[i];
                var item = new Dictionary<string, object> { { "spec", spec } };
                if (br != null && i < br.Info.Count) item["calculated"] = br.Info[i];
                string t = spec.TryGetValue("type", out object tv) ? Convert.ToString(tv) : "";
                if (FurnitureTypes.All.TryGetValue(t, out IFurnitureType ft)) item["type_label"] = ft.Label;
                items.Add(item);
            }
            var d = new Dictionary<string, object> { { "name", Project.Name }, { "count", items.Count }, { "furniture", items } };
            if (errors != null) d["errors"] = errors.Cast<object>().ToList();
            return Ok(d);
        }

        /// <summary>복사본에 바꿔 보고, 검사·계산이 통과하면 반영하고 다시 그린다.</summary>
        private string Commit(Project next, string id, string action, out bool changed)
        {
            changed = false;
            var br = next.Build(Rules);   // SpecError면 위에서 Fail로 바뀜
            OnChanged?.Invoke(next, br);
            Project = next;
            changed = true;
            var d = new Dictionary<string, object> { { "action", action }, { "id", id } };
            int idx = next.Furniture.FindIndex(s => IdOf(s) == id);
            if (idx >= 0 && idx < br.Info.Count) { d["calculated"] = br.Info[idx]; d["spec"] = br.Specs[idx]; }
            if (idx >= 0 && idx < br.Parts.Count && br.Parts[idx].Missing) d["cutlist_warning"] = "재단표에 깊이 등 입력되지 않은 값(?)이 있습니다";
            d["furniture_count"] = next.Furniture.Count;
            return Ok(d);
        }

        private string Add(string type, Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            var spec = new Dictionary<string, object>(args) { ["type"] = type };
            string id = IdOf(spec);
            if (id.Length == 0) return Fail("id(가구 이름)가 필요합니다");
            spec["id"] = id;
            if (Project.Find(id) != null) return Fail($"'{id}' 이름의 가구가 이미 있습니다. 다른 이름을 쓰거나 update_furniture로 고치세요");
            var next = Project.Clone();
            next.Furniture.Add(spec);
            return Commit(next, id, "added", out changed);
        }

        private string Update(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            string id = IdOf(args);
            var next = Project.Clone();
            var spec = next.Find(id);
            if (spec == null) return Fail($"'{id}' 가구가 없습니다. list_furniture로 이름을 확인하세요");
            if (!(args.TryGetValue("changes", out object co) && co is Dictionary<string, object> changes) || changes.Count == 0)
                return Fail("changes에 바꿀 항목을 넣어 주세요");
            foreach (var kv in changes)
            {
                if (kv.Key == "type") return Fail("가구 종류(type)는 바꿀 수 없습니다. 지우고 새로 추가하세요");
                if (kv.Key == "id")
                {
                    string nid = Convert.ToString(kv.Value, CultureInfo.InvariantCulture)?.Trim();
                    if (string.IsNullOrEmpty(nid)) return Fail("새 id가 비어 있습니다");
                    if (nid != id && next.Find(nid) != null) return Fail($"'{nid}' 이름의 가구가 이미 있습니다");
                    spec["id"] = nid;
                    continue;
                }
                if (kv.Value == null) spec.Remove(kv.Key);
                else spec[kv.Key] = kv.Value;
            }
            return Commit(next, IdOf(spec), "updated", out changed);
        }

        private string Copy(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            string id = IdOf(args);
            string nid = args.TryGetValue("new_id", out object n) && n != null ? Convert.ToString(n, CultureInfo.InvariantCulture).Trim() : "";
            var src = Project.Find(id);
            if (src == null) return Fail($"'{id}' 가구가 없습니다. list_furniture로 이름을 확인하세요");
            if (nid.Length == 0) return Fail("new_id(새 가구 이름)가 필요합니다");
            if (Project.Find(nid) != null) return Fail($"'{nid}' 이름의 가구가 이미 있습니다");
            var next = Project.Clone();
            var spec = MiniJson.Clone(src) as Dictionary<string, object>;
            spec["id"] = nid;
            spec.Remove("place_with");   // 복사본은 따로 그림 (겹치려면 changes에 place_with)
            if (args.TryGetValue("changes", out object co) && co is Dictionary<string, object> ch)
                foreach (var kv in ch)
                {
                    if (kv.Key == "type" || kv.Key == "id") continue;
                    if (kv.Value == null) spec.Remove(kv.Key); else spec[kv.Key] = kv.Value;
                }
            next.Furniture.Add(spec);
            return Commit(next, nid, "added", out changed);
        }

        private string SetInfo(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            var next = Project.Clone();
            int n = 0;
            foreach (var kv in args)
            {
                if (!Project.InfoLabels.ContainsKey(kv.Key)) return Fail($"'{kv.Key}'은(는) 도면 정보 항목이 아닙니다 (가능: {string.Join(", ", Project.InfoLabels.Keys)})");
                string v = kv.Value == null ? "" : Convert.ToString(kv.Value, CultureInfo.InvariantCulture).Trim();
                if (v.Length == 0) next.Info.Remove(kv.Key); else next.Info[kv.Key] = v;
                n++;
            }
            if (n == 0) return Fail("바꿀 도면 정보를 넣어 주세요");
            var br = next.Build(Rules);
            OnChanged?.Invoke(next, br);
            Project = next;
            changed = true;
            return Ok(new Dictionary<string, object> { { "info", next.Info } });
        }

        private string Remove(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            string id = IdOf(args);
            var next = Project.Clone();
            int idx = next.Furniture.FindIndex(s => IdOf(s) == id);
            if (idx < 0) return Fail($"'{id}' 가구가 없습니다. list_furniture로 이름을 확인하세요");
            next.Furniture.RemoveAt(idx);
            return Commit(next, id, "removed", out changed);
        }

        private string Cutlist(Dictionary<string, object> args)
        {
            string id = IdOf(args);
            var br = Project.Build(Rules);
            var parts = id.Length == 0 ? br.Parts : br.Parts.Where(p => p.Id == id).ToList();
            if (id.Length > 0 && parts.Count == 0) return Fail($"'{id}' 가구가 없습니다");
            return Ok(new Dictionary<string, object> { { "markdown", Parts.ToMarkdown(parts) } });
        }

        // ---------------- 새 도면 ----------------
        private static readonly char[] BadNameChars = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

        private string NewDrawing(Dictionary<string, object> args)
        {
            string name = args.TryGetValue("name", out object n) ? Convert.ToString(n, CultureInfo.InvariantCulture)?.Trim() ?? "" : "";
            if (name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4).Trim();
            if (name.Length == 0) return Fail("새 도면 이름(name)이 필요합니다");
            if (name.IndexOfAny(BadNameChars) >= 0 || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
                return Fail("파일 이름에 쓸 수 없는 글자(\\ / : * ? \" < > |)가 있습니다");
            if (CreateDrawing == null) return Fail("이 환경에서는 새 도면을 만들 수 없습니다");
            var copy = new Project { Name = name };
            if (args.TryGetValue("copy_ids", out object ci) && ci is List<object> ids)
                foreach (var o in ids)
                {
                    string id = Convert.ToString(o, CultureInfo.InvariantCulture);
                    var f = Project.Find(id);
                    if (f == null) return Fail($"'{id}' 가구가 없습니다");
                    copy.Furniture.Add(MiniJson.Clone(f) as Dictionary<string, object>);
                }
            bool overwrite = args.TryGetValue("overwrite", out object ow) && ow is bool b && b;
            string path;
            try { path = CreateDrawing(name, copy, overwrite); }
            catch (InvalidOperationException e) { return Fail(e.Message); }
            return Ok(new Dictionary<string, object>
            {
                { "created", path }, { "copied", copy.Furniture.Select(f => (object)IdOf(f)).ToList() },
                { "note", "요청이 끝나면 새 도면 창이 열리고 도우미도 새 도면으로 넘어간다. 원래 도면은 그대로 열려 있다." },
            });
        }

        // ---------------- 기억 ----------------

        /// <summary>기억이 바뀐 뒤: 저장하고, 규칙을 다시 읽고, 가구가 있으면 다시 그린다</summary>
        private bool MemoryChanged()
        {
            Memory.Save();
            Rules = ReloadRules();
            if (Project.Furniture.Count == 0) return false;
            var br = Project.Build(Rules);
            OnChanged?.Invoke(Project, br);
            return true;
        }

        private string Remember(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            Memory = LoadMemory();
            string text = args.TryGetValue("text", out object t) ? Convert.ToString(t, CultureInfo.InvariantCulture)?.Trim() ?? "" : "";
            if (text.Length == 0) return Fail("기억할 내용(text)이 비어 있습니다");
            string rule = args.TryGetValue("rule", out object r) && r != null ? Convert.ToString(r, CultureInfo.InvariantCulture).Trim() : "";
            double? value = null;
            if (rule.Length > 0)
            {
                var nums = Rules.AdjustableNumbers();
                if (!nums.ContainsKey(rule))
                    return Fail($"'{rule}'은(는) 바꿀 수 있는 규칙이 아닙니다. 목록: " + string.Join(", ", nums.Keys));
                if (!args.TryGetValue("value", out object v) || v == null) return Fail("rule을 넣었으면 value(새 값)도 필요합니다");
                try { value = Convert.ToDouble(v, CultureInfo.InvariantCulture); }
                catch (FormatException) { return Fail("value는 숫자여야 합니다"); }
                if (value < 0 || value > 10000) return Fail("value는 0~10000 사이여야 합니다");
                string bad = Rules.CheckValue(rule, value.Value);
                if (bad != null) return Fail(bad);
                // 같은 규칙을 전에 정했으면 그 기억은 새 것으로 바꾼다
                Memory.Notes.RemoveAll(n => n.Rule == rule);
                // 바꾼 규칙으로 지금 가구들이 그려지는지 먼저 확인
                var test = ReloadRules(); test.Set(rule, value.Value);
                if (Project.Furniture.Count > 0) Project.Build(test);   // SpecError면 Fail로 바뀜
            }
            Memory.Notes.Add(new UserMemory.Note { Text = text, Rule = rule.Length > 0 ? rule : null, Value = value });
            changed = MemoryChanged() && rule.Length > 0;
            return Ok(new Dictionary<string, object> { { "remembered", text }, { "number", Memory.Notes.Count }, { "redrawn", changed } });
        }

        /// <summary>작도 규칙 바꾸기 = 규칙이 있는 기억 (text가 없으면 규칙 설명으로 만든다)</summary>
        private string SetRule(Dictionary<string, object> args, out bool changed)
        {
            var a = new Dictionary<string, object>(args);
            string rule = a.TryGetValue("rule", out object r) && r != null ? Convert.ToString(r, CultureInfo.InvariantCulture).Trim() : "";
            string text = a.TryGetValue("text", out object t) && t != null ? Convert.ToString(t, CultureInfo.InvariantCulture).Trim() : "";
            if (text.Length == 0)
            {
                string v = a.TryGetValue("value", out object vv) && vv != null ? Convert.ToString(vv, CultureInfo.InvariantCulture) : "?";
                text = (Rules.Help.TryGetValue(rule, out string h) ? h.Split('.')[0] : rule) + " = " + v;
                a["text"] = text;
            }
            return Remember(a, out changed);
        }

        private string Forget(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            Memory = LoadMemory();
            int n;
            try { n = args.TryGetValue("number", out object v) ? (int)Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0; }
            catch (FormatException) { n = 0; }
            if (n < 1 || n > Memory.Notes.Count) return Fail($"번호는 1~{Memory.Notes.Count} 사이여야 합니다");
            var note = Memory.Notes[n - 1];
            Memory.Notes.RemoveAt(n - 1);
            bool redraw = MemoryChanged() && note.Rule != null;
            changed = redraw;
            return Ok(new Dictionary<string, object> { { "forgot", note.Text }, { "redrawn", redraw } });
        }

        private string SaveSymbol(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            Memory = LoadMemory();
            string kind = args.TryGetValue("kind", out object k) ? Convert.ToString(k, CultureInfo.InvariantCulture) : "";
            if (!UserMemory.ShapeKinds.ContainsKey(kind)) return Fail("kind는 " + string.Join(", ", UserMemory.ShapeKinds.Keys) + " 중 하나");
            var shape = CaptureShape?.Invoke();
            if (shape == null || shape.IsEmpty)
                return Fail("도면에서 선택한 선이 없습니다. 사용자에게 기억할 모양(선·폴리선·호·스플라인)을 먼저 선택한 뒤 다시 말해 달라고 하세요.");
            shape.Normalize();
            shape.Label = args.TryGetValue("label", out object l) && l != null ? Convert.ToString(l, CultureInfo.InvariantCulture) : UserMemory.ShapeKinds[kind];
            Memory.Shapes[kind] = shape;
            changed = MemoryChanged();
            var size = shape.Size();
            return Ok(new Dictionary<string, object>
            {
                { "saved", kind }, { "label", shape.Label }, { "lines", shape.Plines.Count + shape.Arcs.Count },
                { "size", $"{Math.Round(size[0])} x {Math.Round(size[1])}" }, { "redrawn", changed },
                { "note", "모양의 맨 위 가운데가 옷걸이 고리 위치(옷봉 바로 위)에 오도록 그린다. 그린 크기 그대로 쓴다." },
            });
        }

        private string ResetSymbol(Dictionary<string, object> args, out bool changed)
        {
            changed = false;
            Memory = LoadMemory();
            string kind = args.TryGetValue("kind", out object k) ? Convert.ToString(k, CultureInfo.InvariantCulture) : "";
            if (!Memory.Shapes.Remove(kind)) return Fail("저장된 내 기호가 없습니다");
            changed = MemoryChanged();
            return Ok(new Dictionary<string, object> { { "reset", kind }, { "redrawn", changed } });
        }

        private string Selection()
        {
            var sel = GetSelection?.Invoke() ?? new List<Picked>();
            return Ok(new Dictionary<string, object>
            {
                { "selected", sel.Select(p => (object)new Dictionary<string, object>
                    { { "id", p.Id }, { "parts", p.Parts.Take(Picked.MaxParts).Cast<object>().ToList() }, { "objects", p.Count } }).ToList() },
                { "note", sel.Count == 0 ? "선택된 AI 가구가 없습니다. 사용자에게 어떤 가구인지 물어보세요." : "" },
            });
        }
    }
}
