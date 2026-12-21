namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Text;
    using System.Threading;

    // 3.1.2: a token request does not follow a redirect.
    public static class V312SecANetTests
    {
        public static void Run()
        {
            WebCall c = new WebCall();
            c.Url = "https://login.microsoftonline.com/contoso.com/v2.0/.well-known/openid-configuration";
            T.Check(HttpWeb.Follows(c), "redirect: a plain read is followed");
            c.Method = "HEAD";
            T.Check(HttpWeb.Follows(c), "redirect: a HEAD is followed");
            c.Method = "GET";
            c.Body = new byte[1];
            T.Check(!HttpWeb.Follows(c), "redirect: nothing with a body is");
            foreach (string m in new string[] { "POST", "PUT", "PATCH", "DELETE" })
            {
                c = new WebCall();
                c.Method = m;
                c.Url = "https://contoso.example/";
                T.Check(!HttpWeb.Follows(c), "redirect: a " + m + " is not followed");
            }
            OverTheWire();
        }

        // The host answers 307 to a second address; the refresh token must not get there.
        static void OverTheWire()
        {
            TcpListener first = new TcpListener(IPAddress.Loopback, 0), second = new TcpListener(IPAddress.Loopback, 0);
            first.Start();
            second.Start();
            try
            {
                string to = "http://127.0.0.1:" + ((IPEndPoint)second.LocalEndpoint).Port + "/";
                Thread th = new Thread(delegate ()
                {
                    try
                    {
                        using (TcpClient t = first.AcceptTcpClient())
                        {
                            t.ReceiveTimeout = 2000;
                            NetworkStream s = t.GetStream();
                            StringBuilder got = new StringBuilder();
                            byte[] b = new byte[4096];
                            while (got.ToString().IndexOf("SECRET", StringComparison.Ordinal) < 0)
                            {
                                int n = s.Read(b, 0, b.Length);
                                if (n <= 0) break;
                                got.Append(Encoding.ASCII.GetString(b, 0, n));
                            }
                            byte[] a = Encoding.ASCII.GetBytes("HTTP/1.1 307 Temporary Redirect\r\nLocation: " + to + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                            s.Write(a, 0, a.Length);
                        }
                    }
                    catch (Exception) { }
                });
                th.IsBackground = true;
                th.Start();
                WebCall c = new WebCall();
                c.Method = "POST";
                c.Url = "http://127.0.0.1:" + ((IPEndPoint)first.LocalEndpoint).Port + "/token";
                c.ContentType = "application/x-www-form-urlencoded";
                c.Body = Encoding.ASCII.GetBytes("refresh_token=SECRET");
                HttpWeb web = new HttpWeb();
                web.TimeoutMs = 5000;
                T.Eq(307, web.Send(c).Status, "redirect: the answer comes back as it is");
                T.Check(!second.Pending(), "redirect: the second host is not asked");
            }
            finally { first.Stop(); second.Stop(); }
        }
    }
}
