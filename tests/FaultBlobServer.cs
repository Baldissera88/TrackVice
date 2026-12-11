namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Threading;

    // One planned failure of the fake blob server.
    public sealed class Fault
    {
        public int Status;
        public string Code;
        public string RetryAfter;
        public string Body;
        public string ContentType;

        public static Fault Answer(int status, string code, string retryAfter)
        {
            Fault f = new Fault();
            f.Status = status;
            f.Code = code;
            f.RetryAfter = retryAfter;
            return f;
        }

        // What a proxy that inspects TLS answers when it blocks a host: a page of its own, not an answer of Azure.
        public static Fault BlockPage()
        {
            Fault f = Answer(403, null, null);
            f.Body = "<html><body><h1>Access denied</h1><p>Fabrikam web gateway: this site is blocked by policy.</p></body></html>";
            f.ContentType = "text/html";
            return f;
        }
    }

    // A container of Azure Blob storage on this computer for the agent's uploads, with failures put in on purpose: no
    // network (the port is closed), dropped connections, throttling with Retry-After, a refused or expired link, a proxy
    // block page, a proxy that wants a sign-in, and a clock of its own. It also answers as a plain HTTP proxy: a request
    // for another host is served the same way and the host is recorded.
    public sealed class FaultBlobServer : IDisposable
    {
        sealed class Blob
        {
            public byte[] Data;
            public string ETag;
            public Dictionary<string, string> Meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        readonly object gate = new object();
        readonly Dictionary<string, Blob> blobs = new Dictionary<string, Blob>(StringComparer.Ordinal);
        readonly Queue<Fault> next = new Queue<Fault>();
        readonly List<string> hosts = new List<string>();
        HttpListener listener;
        readonly string prefix;
        public readonly int Port;
        volatile bool disposed;
        long etags = 1;

        // Answers every request with this until it is set to null.
        public Fault Always;
        // The server's clock against this computer's: the Date header says now plus this.
        public TimeSpan ClockOffset = TimeSpan.Zero;
        public int Requests, Puts, Faulted;

        public FaultBlobServer()
        {
            Random r = new Random();
            for (int k = 0; k < 40 && listener == null; k++)
            {
                int port = r.Next(20000, 60000);
                foreach (string host in new string[] { "*", "127.0.0.1" })
                {
                    string p = "http://" + host + ":" + port + "/";
                    HttpListener x = new HttpListener();
                    x.Prefixes.Add(p);
                    try { x.Start(); listener = x; prefix = p; Port = port; break; }
                    catch (Exception) { try { x.Close(); } catch (Exception) { } }
                }
            }
            if (listener == null) throw new InvalidOperationException("No listener on this computer.");
            Start(listener);
        }

        void Start(HttpListener l)
        {
            for (int i = 0; i < 4; i++)
            {
                Thread th = new Thread(delegate () { Serve(l); });
                th.IsBackground = true;
                th.Start();
            }
        }

        // Whether it also answers for other hosts, as a proxy.
        public bool AnyHost
        {
            get { return prefix.StartsWith("http://*", StringComparison.Ordinal); }
        }

        public string Base
        {
            get { return "http://127.0.0.1:" + Port; }
        }

        // The container link a device is given: Create and Write.
        public string Link
        {
            get { return Base + "/c?sv=2024-01-01&sp=cw&sig=abc"; }
        }

        public void Plan(params Fault[] faults)
        {
            lock (gate) foreach (Fault f in faults) next.Enqueue(f);
        }

        // Forgets the planned failures that were not used.
        public void Clear()
        {
            lock (gate) next.Clear();
        }

        public byte[] Data(string name)
        {
            lock (gate) { Blob b; return blobs.TryGetValue(name, out b) ? b.Data : null; }
        }

        public string Meta(string name, string key)
        {
            lock (gate) { Blob b; string v; return blobs.TryGetValue(name, out b) && b.Meta.TryGetValue(key, out v) ? v : null; }
        }

        public List<string> Hosts
        {
            get { lock (gate) return new List<string>(hosts); }
        }

        // No network: nothing listens on the port, so a connection is refused.
        public void Offline()
        {
            HttpListener l;
            lock (gate) { l = listener; listener = null; }
            if (l != null) { try { l.Close(); } catch (Exception) { } }
        }

        public void Online()
        {
            lock (gate)
            {
                if (listener != null) return;
                for (int k = 0; k < 50; k++)
                {
                    HttpListener x = new HttpListener();
                    x.Prefixes.Add(prefix);
                    try { x.Start(); listener = x; break; }
                    catch (Exception) { try { x.Close(); } catch (Exception) { } Thread.Sleep(100); }
                }
                if (listener == null) throw new InvalidOperationException("The port could not be opened again.");
                Start(listener);
            }
        }

        void Serve(HttpListener l)
        {
            while (!disposed)
            {
                HttpListenerContext c;
                try { c = l.GetContext(); }
                catch (Exception) { return; }
                try { Answer(c); }
                catch (Exception) { try { c.Response.Abort(); } catch (Exception) { } }
            }
        }

        void Answer(HttpListenerContext c)
        {
            Fault f = null;
            lock (gate)
            {
                Requests++;
                hosts.Add(c.Request.Url.Host);
                if (next.Count > 0) f = next.Dequeue();
                else if (Always != null) f = Always;
                if (f != null) Faulted++;
            }
            byte[] body;
            using (MemoryStream ms = new MemoryStream())
            {
                c.Request.InputStream.CopyTo(ms);
                body = ms.ToArray();
            }
            c.Response.Headers["Date"] = DateTime.UtcNow.Add(ClockOffset).ToString("r", CultureInfo.InvariantCulture);
            if (f != null)
            {
                c.Response.StatusCode = f.Status;
                if (f.Code != null) c.Response.Headers["x-ms-error-code"] = f.Code;
                if (f.RetryAfter != null) c.Response.Headers["Retry-After"] = f.RetryAfter;
                if (f.Status == 407) c.Response.Headers["Proxy-Authenticate"] = "Negotiate";
                byte[] text = Encoding.UTF8.GetBytes(f.Body ?? (f.Code != null ? "<?xml version=\"1.0\" encoding=\"utf-8\"?><Error><Code>" + f.Code + "</Code><Message>Fault.</Message></Error>" : ""));
                if (f.ContentType != null) c.Response.ContentType = f.ContentType;
                c.Response.ContentLength64 = text.Length;
                c.Response.OutputStream.Write(text, 0, text.Length);
                c.Response.Close();
                return;
            }
            string name = c.Request.Url.AbsolutePath.TrimStart('/');
            int slash = name.IndexOf('/');
            name = slash >= 0 ? Uri.UnescapeDataString(name.Substring(slash + 1)) : "";
            if (c.Request.HttpMethod == "PUT")
            {
                Blob b = new Blob();
                b.Data = body;
                foreach (string k in c.Request.Headers.AllKeys)
                    if (k.StartsWith("x-ms-meta-", StringComparison.OrdinalIgnoreCase)) b.Meta[k.Substring(10)] = Uri.UnescapeDataString(c.Request.Headers[k]);
                lock (gate)
                {
                    Puts++;
                    b.ETag = "\"0x8DD" + (etags++).ToString("X8", CultureInfo.InvariantCulture) + "\"";
                    blobs[name] = b;
                }
                c.Response.StatusCode = 201;
                c.Response.Headers["ETag"] = b.ETag;
                c.Response.ContentLength64 = 0;
                c.Response.Close();
                return;
            }
            Blob g;
            lock (gate) blobs.TryGetValue(name, out g);
            if (g == null)
            {
                c.Response.StatusCode = 404;
                c.Response.Headers["x-ms-error-code"] = "BlobNotFound";
                c.Response.Close();
                return;
            }
            c.Response.StatusCode = 200;
            c.Response.Headers["ETag"] = g.ETag;
            c.Response.ContentLength64 = g.Data.Length;
            c.Response.OutputStream.Write(g.Data, 0, g.Data.Length);
            c.Response.Close();
        }

        public void Dispose()
        {
            disposed = true;
            Offline();
        }
    }
}
