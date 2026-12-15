using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Policy;
using System.Text;

namespace WaFFL.Evaluation
{

    public interface IHttpClient
    {
        string DownloadString(string uri);

        T GetService<T>() where T : class;
    }

    public interface ICacheTTL
    {
        void PinLastRequestUntil(DateTimeOffset date);
    }

    public interface IExpirableCache
    {
        void ExpireLastRequest();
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

        public T GetService<T>() where T : class
        {
            return default(T);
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

        public T GetService<T>() where T : class
        {
            return this.innerClient.GetService<T>();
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
            string filePath = this.GetCacheFileLocation(uri);

            if (File.Exists(filePath))
            {
                bool cacheExpired = this.IsCacheExpired(uri, filePath);
                if (!cacheExpired)
                {
                    Console.WriteLine("Using Cache - {0}", uri);
                    return File.ReadAllText(filePath);
                }

                var lastWritten = File.GetLastWriteTime(filePath);
                Console.WriteLine("Cache Expired {1} - {0}", uri, lastWritten);
            }

            string data = this.innerClient.DownloadString(uri);

            File.WriteAllText(filePath, data);

            return data;
        }

        public virtual T GetService<T>() where T : class
        {
            return this.innerClient.GetService<T>();
        }

        protected virtual string GetCacheFileLocation(string uri)
        {
            string hash = ComputeSha256Hash(uri);
            return Path.Combine(this.cacheDirectory, $"{hash}.html");
        }

        protected virtual bool IsCacheExpired(string requestUri, string cacheLocationPath)
        {
            TimeSpan expiration = GetExpirationForUri(requestUri);
            DateTime lastWrite = File.GetLastWriteTimeUtc(cacheLocationPath);
            return expiration != TimeSpan.MaxValue && (DateTime.UtcNow - lastWrite) > expiration;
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

    public class ExpirableHttpCache : HttpCache, IExpirableCache
    {
        private string lastRequestFile;

        public ExpirableHttpCache(IHttpClient httpClient, TimeSpan defaultDuration)
            : base(httpClient, defaultDuration)
        {
        }

        public override T GetService<T>()
        {
            if (typeof(T) == typeof(IExpirableCache))
            {
                return this as T;
            }

            return base.GetService<T>();
        }

        protected override string GetCacheFileLocation(string uri)
        {
            this.lastRequestFile = base.GetCacheFileLocation(uri);
            return this.lastRequestFile;
        }

        public void ExpireLastRequest()
        {
            if (this.lastRequestFile != null)
            {
                File.Delete(this.lastRequestFile);
                File.Delete(this.lastRequestFile + ".pinned");
            }
        }
    }

    public class CachePin
    {
        public DateTimeOffset ExpiresOn { get; set; }
    }

    public class DynamicTTLHttpCache : HttpCache, ICacheTTL
    {
        public string overrideFile;

        public DynamicTTLHttpCache(IHttpClient httpClient, TimeSpan defaultDuration, List<Override> expirationOverrides)
            : base(httpClient, defaultDuration, expirationOverrides)
        {

        }

        public override T GetService<T>()
        {
            if (typeof(T) == typeof(ICacheTTL))
            {
                return this as T;
            }

            return base.GetService<T>();
        }

        protected override string GetCacheFileLocation(string uri)
        {
            var filePath = base.GetCacheFileLocation(uri);
            this.overrideFile = filePath + ".pinned";
            return filePath;
        }

        protected override bool IsCacheExpired(string requestUrl, string filePath)
        {
            bool pinned = IsCachePinned(filePath);
            if (pinned)
            {
                // when the cache is pinned, it will never expire and
                // we will never go to the network until the pin expires.
                return false;
            }

            return base.IsCacheExpired(requestUrl, filePath);
        }

        public void PinLastRequestUntil(DateTimeOffset date)
        {
            if (this.overrideFile == null)
            {
                // there was no last request, so we won't do anything.
                return;
            }

            var policy = new CachePin()
            {
                ExpiresOn = date
            };

            var json = JsonConvert.SerializeObject(policy);
            File.WriteAllText(this.overrideFile, json);
        }

        private bool IsCachePinned(string filePath)
        {
            if (File.Exists(this.overrideFile))
            {
                string json = File.ReadAllText(this.overrideFile);
                var policy = JsonConvert.DeserializeObject<CachePin>(json);
                if (policy.ExpiresOn < DateTime.UtcNow)
                {
                    // it has expired, lets remove the file so we
                    // can avoid accessing disk on future requests
                    File.Delete(this.overrideFile);
                }
                else
                {
                    // the policy is active and the cache is pinned.
                    return true;
                }
            }

            return false;
        }
    }
}
