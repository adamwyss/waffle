using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using System.Linq;

namespace WaFFL.Evaluation
{

    public interface IHttpClient
    {
        string DownloadString(string uri);
    }

    public class HttpClient : IHttpClient
    {
        private WebClient webClient;

        private int webRequests;

        public HttpClient()
        {
            webClient = new WebClient();
        }
        public string DownloadString(string uri)
        {
            string data = this.webClient.DownloadString(uri);

            Console.WriteLine("Web Requests {0} - {1}", ++this.webRequests, uri);

            return data;
        }
    }

    public class HttpDelay : IHttpClient
    {
        private readonly Random random;
        private IHttpClient innerClient;
        private int min;
        private int max;

        public HttpDelay(IHttpClient innerClient)
            : this(innerClient, 2000, 5000)
        {
        }

        public HttpDelay(IHttpClient innerClient, int min, int max)
        {
            this.random = new Random();
            this.innerClient = innerClient;
            this.min = min;
            this.max = max;
        }
        public string DownloadString(string uri)
        {
            int delay = this.random.Next(this.min, this.max);
            System.Threading.Thread.Sleep(delay);
            return innerClient.DownloadString(uri);
        }
    }

    public class Override
    {
        public Override(string uri, TimeSpan expiration)
        {
            this.Uri = uri;
            this.Expiration = expiration;
        }   

        public string Uri { get; set; }

        public TimeSpan Expiration { get; set; }
    }

    public class HttpCache : IHttpClient
    {
        public const string DefaultCacheLocation = "cache";

        private readonly IHttpClient innerClient;
        private readonly string cacheDirectory;
        private readonly TimeSpan defaultExpiration;
        private readonly List<Override> expirationOverrides;

        public HttpCache(IHttpClient innerClient, TimeSpan defaultExpiration)
            : this(innerClient, DefaultCacheLocation, defaultExpiration, new List<Override>())
        {
        }

        public HttpCache(IHttpClient innerClient, TimeSpan defaultExpiration, List<Override> expirationOverrides)
            : this(innerClient, DefaultCacheLocation, defaultExpiration, expirationOverrides)
        {
        }

        public HttpCache(IHttpClient innerClient, string cacheDirectory, TimeSpan defaultExpiration, List<Override> expirationOverrides)
        {
            this.innerClient = innerClient;
            this.cacheDirectory = cacheDirectory;
            this.defaultExpiration = defaultExpiration;
            this.expirationOverrides = expirationOverrides;

            if (!Directory.Exists(cacheDirectory))
            {
                Directory.CreateDirectory(cacheDirectory);
            }
        }

        public string DownloadString(string uri)
        {
            string hash = ComputeSha256Hash(uri);
            string filePath = Path.Combine(this.cacheDirectory, $"{hash}.html");

            if (File.Exists(filePath))
            {
                TimeSpan expiration = GetExpirationForUri(uri);

                DateTime lastWrite = File.GetLastWriteTimeUtc(filePath);
                bool cacheExpired = expiration != TimeSpan.MaxValue && (DateTime.UtcNow - lastWrite) > expiration;
                if (!cacheExpired)
                {
                    Console.WriteLine("Using Cache - {0}", uri);
                    return File.ReadAllText(filePath);
                }
                else
                {
                    Console.WriteLine("Cache Expired {1} - {0}", uri, lastWrite);
                }
            }

            string data = this.innerClient.DownloadString(uri);

            File.WriteAllText(filePath, data);

            return data;
        }

        public TimeSpan GetExpirationForUri(string uri)
        {
            var overrride = this.expirationOverrides.SingleOrDefault(o => uri.EndsWith(o.Uri, StringComparison.OrdinalIgnoreCase));
            if (overrride != null)
            {
                return overrride.Expiration;
            }
            
            return this.defaultExpiration;
        }

        private static string ComputeSha256Hash(string rawData)
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(rawData));
                StringBuilder builder = new StringBuilder();

                foreach (var b in bytes)
                    builder.Append(b.ToString("x2"));

                return builder.ToString();
            }
        }
    }
}
