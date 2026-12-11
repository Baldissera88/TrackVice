namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // A small JSON Schema reader for the live view contract: the keywords summary.schema.json uses (type, enum, const,
    // pattern, maxLength, minimum, maximum, maxItems, maxProperties, required, properties, additionalProperties,
    // propertyNames, items, oneOf, $ref to $defs). Returns the first problem, or null.
    public static class LiveViewSchema
    {
        public static string ContractDir()
        {
            foreach (string d in new string[] { Path.Combine("live", "contract"), Path.Combine("web", "live", "contract") })
                if (Directory.Exists(d)) return d;
            return null;
        }

        public static Dictionary<string, object> Load(string name)
        {
            string dir = ContractDir();
            if (dir == null || !File.Exists(Path.Combine(dir, name))) return null;
            return ImeJson.Parse(File.ReadAllText(Path.Combine(dir, name))) as Dictionary<string, object>;
        }

        public static string Validate(object value, Dictionary<string, object> schema)
        {
            return Check(value, schema, schema, "$", 0);
        }

        static Dictionary<string, object> D(object o) { return o as Dictionary<string, object>; }

        static string Check(object v, Dictionary<string, object> s, Dictionary<string, object> root, string path, int depth)
        {
            if (depth > 40) return path + ": too deep";
            object r;
            if (s.TryGetValue("$ref", out r))
            {
                string rf = (string)r;
                if (!rf.StartsWith("#/$defs/", StringComparison.Ordinal)) return path + ": unknown ref " + rf;
                Dictionary<string, object> target = D(D(root["$defs"])[rf.Substring(8)]);
                return Check(v, target, root, path, depth + 1);
            }
            if (s.TryGetValue("oneOf", out r))
            {
                int ok = 0;
                foreach (object o in (List<object>)r) if (Check(v, D(o), root, path, depth + 1) == null) ok++;
                if (ok != 1) return path + ": matches " + ok + " of oneOf";
            }
            if (s.TryGetValue("type", out r))
            {
                List<string> types = new List<string>();
                if (r is string) types.Add((string)r);
                else foreach (object o in (List<object>)r) types.Add((string)o);
                bool okType = false;
                foreach (string t in types) if (IsType(v, t)) okType = true;
                if (!okType) return path + ": not " + string.Join("|", types.ToArray()) + " (" + (v == null ? "null" : v.GetType().Name) + ")";
            }
            if (s.TryGetValue("const", out r) && !Same(v, r)) return path + ": not the constant";
            if (s.TryGetValue("enum", out r))
            {
                bool any = false;
                foreach (object o in (List<object>)r) if (Same(v, o)) any = true;
                if (!any) return path + ": not in enum (" + v + ")";
            }
            string str = v as string;
            if (str != null)
            {
                if (s.TryGetValue("maxLength", out r) && str.Length > (long)r) return path + ": longer than " + r + " (" + str.Length + ")";
                if (s.TryGetValue("pattern", out r) && !Regex.IsMatch(str, (string)r)) return path + ": does not match " + r + " (" + str + ")";
            }
            if (v is long || v is double)
            {
                double n = Convert.ToDouble(v);
                if (s.TryGetValue("minimum", out r) && n < Convert.ToDouble(r)) return path + ": below " + r;
                if (s.TryGetValue("maximum", out r) && n > Convert.ToDouble(r)) return path + ": above " + r;
            }
            List<object> list = v as List<object>;
            if (list != null)
            {
                if (s.TryGetValue("maxItems", out r) && list.Count > (long)r) return path + ": more than " + r + " items";
                if (s.TryGetValue("items", out r))
                    for (int i = 0; i < list.Count; i++)
                    {
                        string p = Check(list[i], D(r), root, path + "[" + i + "]", depth + 1);
                        if (p != null) return p;
                    }
            }
            Dictionary<string, object> obj = D(v);
            if (obj != null)
            {
                if (s.TryGetValue("maxProperties", out r) && obj.Count > (long)r) return path + ": more than " + r + " properties";
                if (s.TryGetValue("required", out r)) foreach (object k in (List<object>)r) if (!obj.ContainsKey((string)k)) return path + ": " + k + " is missing";
                Dictionary<string, object> props = s.ContainsKey("properties") ? D(s["properties"]) : new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in obj)
                {
                    if (s.TryGetValue("propertyNames", out r))
                    {
                        string p = Check(kv.Key, D(r), root, path + "." + kv.Key + "(name)", depth + 1);
                        if (p != null) return p;
                    }
                    object ps;
                    if (props.TryGetValue(kv.Key, out ps))
                    {
                        string p = Check(kv.Value, D(ps), root, path + "." + kv.Key, depth + 1);
                        if (p != null) return p;
                    }
                    else if (s.TryGetValue("additionalProperties", out r))
                    {
                        if (r is bool && !(bool)r) return path + ": " + kv.Key + " is not allowed";
                        if (D(r) != null) { string p = Check(kv.Value, D(r), root, path + "." + kv.Key, depth + 1); if (p != null) return p; }
                    }
                }
            }
            return null;
        }

        static bool IsType(object v, string t)
        {
            switch (t)
            {
                case "null": return v == null;
                case "string": return v is string;
                case "boolean": return v is bool;
                case "integer": return v is long || (v is double && (double)v == Math.Floor((double)v));
                case "number": return v is long || v is double;
                case "array": return v is List<object>;
                case "object": return v is Dictionary<string, object>;
                default: return false;
            }
        }

        static bool Same(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if ((a is long || a is double) && (b is long || b is double)) return Convert.ToDouble(a) == Convert.ToDouble(b);
            return a.Equals(b);
        }

        public static int Depth(object v)
        {
            List<object> l = v as List<object>;
            Dictionary<string, object> d = v as Dictionary<string, object>;
            int m = 0;
            if (l != null) foreach (object o in l) m = Math.Max(m, Depth(o));
            else if (d != null) foreach (object o in d.Values) m = Math.Max(m, Depth(o));
            else return 0;
            return m + 1;
        }
    }
}
