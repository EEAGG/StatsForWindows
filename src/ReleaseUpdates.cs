using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Stats
{
    internal static class ReleaseUpdates
    {
        internal const string Home = "https://github.com/EEAGG/StatsForWindows";
        internal const string Latest = Home + "/releases/latest";
        internal static readonly Version Current = Version.Parse(typeof(ReleaseUpdates).Assembly.GetName().Version.ToString(3));
        const int Limit = 32 * 1024 * 1024;

        internal static Version ParseRelease(string location)
        {
            const string prefix = Home + "/releases/tag/v";
            if (location == null || !location.StartsWith(prefix, StringComparison.Ordinal)) return null;
            string tag = location.Substring(prefix.Length);
            Version v;
            return Regex.IsMatch(tag, @"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") &&
                Version.TryParse(tag, out v) && tag == v.ToString() ? v : null;
        }

        static HttpWebRequest Request(string url)
        {
            // Legacy framework compilers can leave the process on pre-TLS 1.2 defaults.
            if (ServicePointManager.SecurityProtocol != 0 && (ServicePointManager.SecurityProtocol & (SecurityProtocolType)3072) == 0)
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.AllowAutoRedirect = false;
            request.UserAgent = "StatsForWindows/" + Current;
            request.Timeout = request.ReadWriteTimeout = 15000;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            return request;
        }

        // The public latest release redirect works without a GitHub account or API token.
        internal static Version Check()
        {
            return Retry(CheckOnce, CancellationToken.None);
        }

        internal static T Retry<T>(Func<T> operation, CancellationToken cancel)
        {
            for (int attempt = 0; ; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                try { return operation(); }
                catch (WebException error)
                {
                    var response = error.Response as HttpWebResponse;
                    int code = response == null ? 0 : (int)response.StatusCode;
                    if (response != null) response.Dispose();
                    cancel.ThrowIfCancellationRequested();
                    if (attempt >= 2) throw;
                    switch (error.Status)
                    {
                        case WebExceptionStatus.ProtocolError:
                            if (code != 408 && code != 502 && code != 503 && code != 504) throw;
                            break;
                        case WebExceptionStatus.ConnectFailure:
                        case WebExceptionStatus.NameResolutionFailure:
                        case WebExceptionStatus.Timeout:
                        case WebExceptionStatus.KeepAliveFailure:
                        case WebExceptionStatus.ConnectionClosed:
                        case WebExceptionStatus.SendFailure:
                        case WebExceptionStatus.ReceiveFailure:
                        case WebExceptionStatus.SecureChannelFailure:
                            break;
                        default: throw;
                    }
                }
                catch (IOException)
                {
                    // A response stream can fail after receiving the headers.
                    if (attempt >= 2) throw;
                }
                cancel.WaitHandle.WaitOne(attempt == 0 ? 1000 : 3000);
            }
        }

        static Version CheckOnce()
        {
            using (var response = (HttpWebResponse)Request(Latest).GetResponse())
            {
                var version = ParseRelease(response.Headers["Location"]);
                if (version == null) throw new InvalidDataException();
                return version;
            }
        }

        static byte[] Fetch(string url, int limit, CancellationToken cancel)
        {
            // Refresh the signed redirect on retry, without re-fetching completed assets.
            return Retry(() => FetchOnce(url, limit, cancel), cancel);
        }

        static byte[] FetchOnce(string url, int limit, CancellationToken cancel)
        {
            for (int i = 0; i < 4; i++)
            {
                cancel.ThrowIfCancellationRequested();
                var request = Request(url);
                using (cancel.Register(request.Abort))
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                    {
                        var next = new Uri(response.ResponseUri, response.Headers["Location"]);
                        if (next.Scheme != "https" || !next.IsDefaultPort || next.UserInfo != "" ||
                            (next.Host != "release-assets.githubusercontent.com" && next.Host != "objects.githubusercontent.com"))
                            throw new InvalidDataException();
                        url = next.AbsoluteUri;
                        continue;
                    }
                    if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > limit)
                        throw new InvalidDataException();
                    using (var stream = response.GetResponseStream())
                    {
                        var data = ReadLimited(stream, limit);
                        if (response.ContentLength >= 0 && response.ContentLength != data.Length)
                            throw new EndOfStreamException();
                        return data;
                    }
                }
            }
            throw new InvalidDataException();
        }

        static byte[] ReadLimited(Stream stream, int limit)
        {
            using (var output = new MemoryStream())
            {
                var buffer = new byte[32768];
                int length;
                while ((length = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + length > limit) throw new InvalidDataException();
                    output.Write(buffer, 0, length);
                }
                return output.ToArray();
            }
        }

        internal static byte[] Download(Version version, CancellationToken cancel)
        {
            string name = "Stats-" + version + "-x64.zip";
            string url = Home + "/releases/download/v" + version + "/" + name;
            string checksum = Encoding.ASCII.GetString(Fetch(url + ".sha256", 512, cancel)).Trim();
            var archive = Fetch(url, Limit, cancel);
            return Verify(archive, checksum, name);
        }

        internal static byte[] Verify(byte[] archive, string checksum, string name)
        {
            using (var sha = SHA256.Create())
            {
                var digest = BitConverter.ToString(sha.ComputeHash(archive)).Replace("-", "");
                if (!string.Equals(digest + "  " + name, checksum, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
            }
            // The portable application is self-contained. Never extract arbitrary ZIP paths.
            using (var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read))
            {
                var entries = zip.Entries.Where(e => e.FullName == "Stats.exe").ToArray();
                if (entries.Length != 1 || entries[0].Length <= 0 || entries[0].Length > Limit) throw new InvalidDataException();
                using (var stream = entries[0].Open()) return ReadLimited(stream, Limit);
            }
        }

        internal static void Install(string path, byte[] exe, Version version, Action<string> restart)
        {
            if (version <= Current) throw new InvalidDataException();
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backup = path + ".v" + Current + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".bak";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) output.Write(exe, 0, exe.Length);
                var assembly = AssemblyName.GetAssemblyName(temp);
                if (assembly.Name != "Stats" || assembly.Version.ToString(3) != version.ToString()) throw new InvalidDataException();
                File.Replace(temp, path, backup);
                try { restart(path); }
                catch
                {
                    // Windows still maps the running process from backup. Rename it back
                    // without opening it for write access as ReplaceFile would do.
                    File.Move(path, temp);
                    File.Move(backup, path);
                    throw;
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static void Open(string url)
        {
            try { using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { } }
            catch (System.ComponentModel.Win32Exception) { System.Windows.MessageBox.Show(url, "Stats"); }
        }
    }
}
