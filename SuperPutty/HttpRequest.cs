/*
 * Copyright (c) 2009 - 2015 Jim Radford http://www.jimradford.com
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in
 * all copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
 * THE SOFTWARE.
 */
using System;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;

namespace SuperPutty
{
    public class httpRequest
    {
        private static readonly Lazy<HttpClient> SharedHttpClient = new Lazy<HttpClient>(() =>
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0.0";
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SuperPuttyPro/" + version);
            return client;
        });

        public static HttpClient SharedClient => SharedHttpClient.Value;

        public void MakeRequest(string url, Action<bool, string> callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ||
                (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
            {
                callback(false, "Invalid URL scheme.");
                return;
            }

            _ = ExecuteRequestAsync(uri, callback);
        }

        private static async Task ExecuteRequestAsync(Uri uri, Action<bool, string> callback)
        {
            try
            {
                using (HttpResponseMessage response = await SharedClient.GetAsync(uri).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (content.Length > 0)
                    {
                        callback(true, content);
                    }
                }
            }
            catch (Exception ex)
            {
                callback(false, ex.Message);
            }
        }
    }
}
