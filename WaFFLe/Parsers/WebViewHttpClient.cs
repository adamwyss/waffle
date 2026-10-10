using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;

namespace WaFFL.Evaluation
{
    public sealed class WebViewHttpClient : IHttpClient, IDisposable
    {
        private readonly TimeSpan renderDelay;
        private bool disposed;

        public WebViewHttpClient()
            : this(TimeSpan.FromSeconds(5))
        {
        }

        public WebViewHttpClient(int renderDelayMilliseconds)
            : this(TimeSpan.FromMilliseconds(renderDelayMilliseconds))
        {
        }

        public WebViewHttpClient(TimeSpan renderDelay)
        {
            this.renderDelay = renderDelay < TimeSpan.Zero ? TimeSpan.Zero : renderDelay;
        }

        public string DownloadString(string uri)
        {
            if (string.IsNullOrWhiteSpace(uri))
            {
                throw new ArgumentException("URI cannot be null or empty.", nameof(uri));
            }

            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            var thread = new Thread(() =>
            {
                try
                {
                    using (var form = new Form())
                    {
                        form.ShowInTaskbar = false;
                        form.Width = 800;
                        form.Height = 600;

                        var webView = new WebView2
                        {
                            Dock = DockStyle.Fill
                        };

                        form.Controls.Add(webView);

                        webView.NavigationCompleted += async (s, e) =>
                        {
                            try
                            {
                                await Task.Delay(this.renderDelay);

                                string raw = await webView.ExecuteScriptAsync("document.documentElement.outerHTML");
                                string result = string.Empty;

                                if (!string.IsNullOrEmpty(raw))
                                {
                                    try
                                    {
                                        result = JsonConvert.DeserializeObject<string>(raw);
                                    }
                                    catch
                                    {
                                        result = raw.Trim('"');
                                    }
                                }

                                tcs.TrySetResult(result ?? string.Empty);
                            }
                            catch (Exception ex)
                            {
                                tcs.TrySetException(ex);
                            }
                            finally
                            {
                                if (!form.IsDisposed)
                                {
                                    form.BeginInvoke(new Action(() => form.Close()));
                                }
                            }
                        };

                        form.Load += async (s, e) =>
                        {
                            try
                            {
                                await webView.EnsureCoreWebView2Async();
                                webView.CoreWebView2.Settings.IsScriptEnabled = true;
                                webView.CoreWebView2.Settings.IsWebMessageEnabled = true;
                                webView.CoreWebView2.Navigate(uri);
                            }
                            catch (Exception ex)
                            {
                                tcs.TrySetException(ex);
                                form.Close();
                            }
                        };

                        Application.Run(form);
                    }

                    if (!tcs.Task.IsCompleted)
                    {
                        tcs.TrySetCanceled();
                    }
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();

            return tcs.Task.GetAwaiter().GetResult();
        }

        public void Dispose()
        {
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
        }

        public T GetService<T>() where T : class
        {
            return null;
        }
    }
}
