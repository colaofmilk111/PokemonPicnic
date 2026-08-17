using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace PokemonPicnic.Network
{
    public enum HttpMethod { GET, POST, PUT, DELETE }

    public struct HttpResponse
    {
        public bool ok;
        public int status;
        public string body;
        public string error;

        public override string ToString() => ok
            ? $"[{status}] {body}"
            : $"[ERR {status}] {error} :: {body}";
    }

    /// <summary>
    /// 基于 UnityWebRequest 的异步封装。WebGL 下底层走浏览器 fetch，支持 CORS。
    /// 提供 GET/POST/PUT/DELETE，返回 Task&lt;HttpResponse&gt;。
    /// </summary>
    public static class UnityHttpClient
    {
        public static Task<HttpResponse> SendAsync(
            HttpMethod method,
            string url,
            string jsonBody = null,
            string bearerToken = null,
            int timeoutSeconds = 15)
        {
            var tcs = new TaskCompletionSource<HttpResponse>();

            // 注意：不能用 using 包裹 req —— SendWebRequest 是异步的，
            // 在请求仍在飞行时 Dispose 会中止请求。改为在完成回调内释放。
            var req = new UnityWebRequest(url, method.ToString());
            if (!string.IsNullOrEmpty(jsonBody))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                req.uploadHandler = new UploadHandlerRaw(bytes) { contentType = "application/json" };
            }
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Accept", "application/json");
            if (!string.IsNullOrEmpty(bearerToken))
                req.SetRequestHeader("Authorization", "Bearer " + bearerToken);
            req.timeout = timeoutSeconds;

            var op = req.SendWebRequest();
            op.completed += _ =>
            {
#if UNITY_2020_1_OR_NEWER
                bool success = req.result == UnityWebRequest.Result.Success;
#else
                bool success = !req.isHttpError && !req.isNetworkError;
#endif
                var resp = new HttpResponse
                {
                    ok = success,
                    status = (int)req.responseCode,
                    body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty,
                    error = req.error
                };
                tcs.SetResult(resp);
                req.Dispose();
            };
            return tcs.Task;
        }

        public static Task<HttpResponse> GetAsync(string url, string token = null)
            => SendAsync(HttpMethod.GET, url, null, token);

        public static Task<HttpResponse> PostAsync(string url, string jsonBody, string token = null)
            => SendAsync(HttpMethod.POST, url, jsonBody, token);
    }
}
