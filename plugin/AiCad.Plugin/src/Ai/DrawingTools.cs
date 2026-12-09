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
    public sealed class DrawingTools
    {
        public Project Project;
        public readonly Rules Rules;
        /// <summary>가구 목록이 바뀌었을 때 도면을 다시 그리는 콜백 (AutoCAD에서는 Drawer로 그림)</summary>
        public Action<Project, BuildResult> OnChanged;
        /// <summary>도면에서 사용자가 선택한 AI 가구 id들 (없으면 null)</summary>
        public Func<List<string>> GetSelection;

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
                    Description = "현재 도면에 있는 가구 목록과 각 가구의 사양·계산 결과(통 폭, 하부장·상부장 높이 등)를 본다. 수정 전에 먼저 확인할 것.",
                    Schema = Obj(new Dictionary<string, object>(), new List<object>()),
                },
            };
            foreach (var ft in FurnitureTypes.All.Values)
            {
                defs.Add(new ToolDef
                {
                    Name = "add_" + ft.TypeName,
                    Description = $"{ft.Label}를 새로 추가하고 도면에 그린다. {ft.Description} 치수가 빠졌으면 추측하지 말고 사용자에게 물어볼 것.",
                    Schema = Schema.FurnitureSchema(ft),
                });
            }
            defs.Add(new ToolDef
            {
                Name = "update_furniture",
                Description = "기존 가구의 사양 일부를 바꾸고 다시 그린다. changes에는 바꿀 항목만 넣는다. 선택 항목을 없애려면 값을 null로. " +
                              "가능한 항목은 그 가구 종류의 add_ 도구 입력과 같다. 종류(type)는 바꿀 수 없다.",
                Schema = Obj(new Dictionary<string, object>
                {
                    { "id", Str("바꿀 가구의 id") },
                    { "changes", new Dictionary<string, object> { { "type", "object" }, { "description", "바꿀 항목과 새 값. 예: {\"shelves_per_section\": 4}" } } },
                }, new List<object> { "id", "changes" }),
            });
            defs.Add(new ToolDef
            {
                Name = "remove_furniture",
                Description = "가구 하나를 도면과 목록에서 지운다. 사용자가 분명히 지우라고 했을 때만 쓴다.",
                Schema = Obj(new Dictionary<string, object> { { "id", Str("지울 가구의 id") } }, new List<object> { "id" }),
            });
            defs.Add(new ToolDef
            {
                Name = "get_cutlist",
                Description = "재단표(판재 부재·두께·치수·수량)와 철물 목록을 본다. id를 주면 그 가구만.",
                Schema = Obj(new Dictionary<string, object> { { "id", Str("가구 id (없으면 전체)") } }, new List<object>()),
            });
            defs.Add(new ToolDef
            {
                Name = "get_selection",
                Description = "사용자가 오토캐드 도면에서 지금 선택해 둔 가구가 무엇인지 본다. 사용자가 '이거', '선택한 것'이라고 할 때 쓴다.",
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
            var ids = GetSelection?.Invoke();
            return Ok(new Dictionary<string, object>
            {
                { "selected_ids", (ids ?? new List<string>()).Cast<object>().ToList() },
                { "note", ids == null || ids.Count == 0 ? "선택된 AI 가구가 없습니다. 사용자에게 어떤 가구인지 물어보세요." : "" },
            });
        }
    }
}
