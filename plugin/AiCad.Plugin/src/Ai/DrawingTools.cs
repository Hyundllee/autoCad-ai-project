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
        public readonly Rules Rules;
        /// <summary>가구 목록이 바뀌었을 때 도면을 다시 그리는 콜백 (AutoCAD에서는 Drawer로 그림)</summary>
        public Action<Project, BuildResult> OnChanged;
        /// <summary>도면에서 사용자가 선택한 AI 가구와 부분들 (없으면 null)</summary>
        public Func<List<Picked>> GetSelection;

        public DrawingTools(Project project, Rules rules)
        {
            Project = project;
            Rules = rules;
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
            return defs;
        }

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
                    case "get_cutlist": return Cutlist(call.Args);
                    case "get_selection": return Selection();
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
