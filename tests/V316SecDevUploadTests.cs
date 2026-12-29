namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Threading;

    // 3.1.6: a file of a session that another writer changed in the storage is noticed by the agent that wrote it, and
    // the session says so. And the Markdown link a device's text could put into a Teams alert card is no link.
    public static class V316SecDevUploadTests
    {
        // A container that keeps an ETag for each blob and follows If-Match on a PUT, as Azure Blob storage does.
        sealed class Container : IDisposable
        {
            public readonly Dictionary<string, byte[]> Data = new Dictionary<string, byte[]>();
            public readonly Dictionary<string, string> Tags = new Dictionary<string, string>();
            public readonly List<string> IfMatch = new List<string>();
            readonly HttpListener listener;
            public readonly string Link;
            int n = 1;
            volatile bool stop;
            public bool NoETag;

            public Container()
            {
                Random r = new Random();
                for (int k = 0; k < 40 && listener == null; k++)
                {
                    int port = r.Next(20000, 60000);
                    HttpListener x = new HttpListener();
                    x.Prefixes.Add("http://127.0.0.1:" + port + "/");
                    try { x.Start(); listener = x; Link = "http://127.0.0.1:" + port + "/c?sv=2024-01-01&sp=cw&sig=abc"; }
                    catch (Exception) { try { x.Close(); } catch (Exception) { } }
                }
                Thread t = new Thread(Serve);
                t.IsBackground = true;
                t.Start();
            }

            // What another holder of the upload link does: writes the blob, without asking what is there.
            public void WriteAsOther(string name, string text)
            {
                lock (Data) { Data[name] = Encoding.UTF8.GetBytes(text); Tags[name] = "\"0x8DE" + (n++).ToString("X8") + "\""; }
            }

            public void Remove(string name)
            {
                lock (Data) { Data.Remove(name); Tags.Remove(name); }
            }

            void Serve()
            {
                while (!stop)
                {
                    HttpListenerContext c;
                    try { c = listener.GetContext(); }
                    catch (Exception) { return; }
                    try
                    {
                        string name = Uri.UnescapeDataString(c.Request.Url.AbsolutePath.Substring(3));
                        using (MemoryStream ms = new MemoryStream())
                        {
                            c.Request.InputStream.CopyTo(ms);
                            string want = c.Request.Headers["If-Match"];
                            lock (Data)
                            {
                                IfMatch.Add(want);
                                string have;
                                Tags.TryGetValue(name, out have);
                                if (want != null && want != have)
                                {
                                    c.Response.StatusCode = 412;
                                    c.Response.Headers["x-ms-error-code"] = "ConditionNotMet";
                                }
                                else
                                {
                                    Data[name] = ms.ToArray();
                                    Tags[name] = "\"0x8DD" + (n++).ToString("X8") + "\"";
                                    c.Response.StatusCode = 201;
                                    if (!NoETag) c.Response.Headers["ETag"] = Tags[name];
                                }
                            }
                        }
                        c.Response.ContentLength64 = 0;
                        c.Response.Close();
                    }
                    catch (Exception) { }
                }
            }

            public void Dispose()
            {
                stop = true;
                try { listener.Close(); } catch (Exception) { }
            }
        }

        public static void Run()
        {
            OtherWriter();
            Cards();
        }

        static void OtherWriter()
        {
            const string name = "sessions/5f0c1a2b-3d4e-4f60-8a7b-9c0d1e2f3a4b.json.gz";
            using (Container c = new Container())
            {
                AzureStore store = new AzureStore(c.Link);
                byte[] one = Encoding.UTF8.GetBytes("one"), two = Encoding.UTF8.GetBytes("two"), three = Encoding.UTF8.GetBytes("three");
                store.Put(name, one, null);
                T.Check(c.IfMatch.Count == 1 && c.IfMatch[0] == null, "other writer: the first upload of a name asks for nothing");
                store.Put(name, two, null);
                T.Check(c.IfMatch.Count == 2 && c.IfMatch[1] != null && c.IfMatch[1].StartsWith("\"0x8DD", StringComparison.Ordinal), "other writer: the next one says which version it wrote last: " + c.IfMatch[1]);
                T.Eq(0, store.OtherWriter, "other writer: nothing is noticed while only this agent writes");
                Session s = new Session();
                Agent.NoteOtherWriter(store, s);
                T.Check(s.GetInfo(Agent.OtherWriterInfo) == null, "other writer: and the session says nothing");

                // Someone with the upload link writes over the session of this device.
                c.WriteAsOther(name, "{\"computer\":\"CONTOSO-LT0417\",\"state\":\"failed\"}");
                store.Put(name, three, null);
                T.Eq(1, store.OtherWriter, "other writer: a file changed by another writer is noticed at the next upload");
                T.Eq(name, store.OtherWriterName, "other writer: with its name");
                T.Eq("three", Encoding.UTF8.GetString(c.Data[name]), "other writer: and the agent's own file is in the storage again");
                Agent.NoteOtherWriter(store, s);
                string info = s.GetInfo(Agent.OtherWriterInfo);
                T.Check(info != null && info.Contains("changed or removed a file of this session") && info.Contains(name) && info.Contains("once") && info.Contains("customer code"), "other writer: the session says so, for the viewer: " + info);
                store.Put(name, one, null);
                T.Eq(1, store.OtherWriter, "other writer: the upload after it is the agent's own again");

                // Removed, as a clean-up or the attacker would: also not what the agent wrote.
                c.Remove(name);
                store.Put(name, two, null);
                T.Eq(2, store.OtherWriter, "other writer: a file that was removed is noticed too");
                T.Check(c.Data.ContainsKey(name), "other writer: and written again");
                Agent.NoteOtherWriter(store, s);
                T.Check(s.GetInfo(Agent.OtherWriterInfo).Contains("2 times"), "other writer: the session counts them");

                // Other names are not mixed up, and a storage that names no version is used as before.
                store.Put("logs/a.zip", one, null);
                T.Check(c.IfMatch[c.IfMatch.Count - 1] == null, "other writer: each name has its own version");
                c.NoETag = true;
                store.Put("logs/b.zip", one, null);
                store.Put("logs/b.zip", two, null);
                T.Check(c.IfMatch[c.IfMatch.Count - 1] == null && store.OtherWriter == 2, "other writer: without an ETag nothing is asked");

                // A new store, as after a restart of the agent, does not know what the one before wrote.
                AzureStore again = new AzureStore(c.Link);
                c.WriteAsOther(name, "x");
                again.Put(name, one, null);
                T.Eq(0, again.OtherWriter, "other writer: the first upload after a restart is not checked (said in the notes)");
            }
            string src = File.ReadAllText(Path.Combine("src", "Agent.cs"));
            T.Check(src.Contains("store.Put(AgentData.BlobName(id), data, summary);\n                NoteOtherWriter(store, s);") || src.Contains("store.Put(AgentData.BlobName(id), data, summary);\r\n                NoteOtherWriter(store, s);"), "other writer: the agent looks after every upload of the session");
        }

        static void Cards()
        {
            Alert a = new Alert();
            a.Key = "k";
            a.Level = "error";
            a.Title = "Failed: [Sign in again](https://login.contoso.example/reset) on CONTOSO-LT0417";
            a.Text = "The app [Company Portal](https://evil.example/cp) failed with 0x87D1041C. See [docs](http://x.example).";
            a.Facts.Add(new Pair("Device", "CONTOSO-LT0417"));
            a.Facts.Add(new Pair("App", "[Open the report](https://evil.example/r)"));
            string json = AlertSender.Payload(a);
            int card = json.IndexOf("\"attachments\"", StringComparison.Ordinal);
            string plain = json.Substring(0, card), body = json.Substring(card);
            T.Check(body.IndexOf("](", StringComparison.Ordinal) < 0, "cards: no ]( is left in the card, so Teams makes no link of a device's text");
            T.Check(body.Contains("[Sign in again]\u200B(https://login.contoso.example/reset)") && body.Contains("[Open the report]\u200B(https://evil.example/r)"), "cards: the text reads the same, with the address in sight");
            T.Check(plain.Contains("[Sign in again](https://login.contoso.example/reset)"), "cards: the plain text for other receivers is as it was");
            T.Eq("CONTOSO-LT0417 (3 of 12)", AlertSender.CardText("CONTOSO-LT0417 (3 of 12)"), "cards: a text without ]( is not changed");
            T.Eq("", AlertSender.CardText(null), "cards: no text");
            Alert clean = new Alert();
            clean.Key = "k";
            clean.Level = "info";
            clean.Title = "Deployment done";
            clean.Text = "CONTOSO-LT0417 finished in 42 minutes.";
            T.Check(AlertSender.Payload(clean).IndexOf('\u200B') < 0, "cards: an ordinary alert is sent as before");
        }
    }
}
