namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // A made-up Graph for the Mobile reading tests: answers by address, and a $batch that is answered from the same table.
    public sealed class V310FakeGraph : IGraph
    {
        public const string Beta = "https://graph.microsoft.com/beta";
        // Returns the answer for an address, or throws GraphException (inner batch calls turn that into a status).
        public Func<string, Dictionary<string, object>> OnGet = delegate (string url) { return new Dictionary<string, object>(); };
        public Func<string, string, Dictionary<string, object>> OnPost = delegate (string url, string body) { return new Dictionary<string, object>(); };
        public bool BatchRefused;
        public readonly List<string> Gets = new List<string>();
        public readonly List<string> Posts = new List<string>();
        public readonly List<string> Bodies = new List<string>();
        public int Batches;
        // Posts that were sent inside a batch.
        public int InnerPosts;

        public Dictionary<string, object> Get(string url)
        {
            Gets.Add(url);
            return OnGet(url);
        }

        public Dictionary<string, object> Post(string url, string body)
        {
            Posts.Add(url);
            Bodies.Add(body);
            if (url.EndsWith("$batch", StringComparison.Ordinal))
            {
                Batches++;
                if (BatchRefused) throw new GraphException("The batch is not allowed.", 400);
                return Batch(body);
            }
            return OnPost(url, body);
        }

        Dictionary<string, object> Batch(string body)
        {
            Dictionary<string, object> req = (Dictionary<string, object>)ImeJson.Parse(body);
            List<object> outp = new List<object>();
            foreach (object o in (List<object>)req["requests"])
            {
                Dictionary<string, object> r = (Dictionary<string, object>)o;
                string id = (string)r["id"];
                Dictionary<string, object> item = SetupJson.Obj("id", id);
                try
                {
                    Dictionary<string, object> a;
                    if (r.ContainsKey("method") && (string)r["method"] == "POST")
                    {
                        // A report asked inside the batch: it is a post of its own for the tests that count them.
                        InnerPosts++;
                        Posts.Add(Beta + (string)r["url"]);
                        Bodies.Add(SetupJson.Write(r.ContainsKey("body") ? r["body"] : null));
                        a = OnPost(Beta + (string)r["url"], SetupJson.Write(r.ContainsKey("body") ? r["body"] : null));
                    }
                    else
                    {
                        Gets.Add(Beta + (string)r["url"]);
                        a = OnGet(Beta + (string)r["url"]);
                    }
                    item["status"] = 200L;
                    item["body"] = a;
                }
                catch (GraphWaitException w)
                {
                    item["status"] = 429L;
                    item["headers"] = SetupJson.Obj("Retry-After", ((int)w.RetryAfter.Value.TotalSeconds).ToString());
                    item["body"] = SetupJson.Obj("error", SetupJson.Obj("code", "TooManyRequests", "message", "Slow down."));
                }
                catch (GraphException e)
                {
                    item["status"] = (long)e.Status;
                    item["body"] = SetupJson.Obj("error", SetupJson.Obj("code", "Err", "message", e.Message));
                }
                outp.Add(item);
            }
            return SetupJson.Obj("responses", outp);
        }

        public static string Fixture(string name)
        {
            string rel = Path.Combine(Path.Combine("tests", "fixtures"), Path.Combine("mobile", name));
            if (File.Exists(rel)) return File.ReadAllText(rel);
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6 && dir != null; i++)
            {
                string p = Path.Combine(dir, rel);
                if (File.Exists(p)) return File.ReadAllText(p);
                dir = Path.GetDirectoryName(dir);
            }
            throw new FileNotFoundException(name);
        }

        public static Dictionary<string, object> Json(string name)
        {
            return (Dictionary<string, object>)ImeJson.Parse(Fixture(name));
        }

        public static GraphException Status(int status, string message)
        {
            return new GraphException(message, status);
        }

        public static GraphWaitException Wait(DateTime until, int seconds)
        {
            return new GraphWaitException("Microsoft Graph asked TrackVice to wait.", 429, until, TimeSpan.FromSeconds(seconds));
        }
    }
}
