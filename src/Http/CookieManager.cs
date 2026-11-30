using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WodToolKit.Http
{
    /// <summary>
    /// Cookie 管理器（完整实现）
    /// </summary>
    public class CookieManager
    {
        private readonly Dictionary<string, string> _cookies = new Dictionary<string, string>();
        private readonly object _cookieLock = new object();

        /// <summary>
        /// 设置单个 Cookie
        /// </summary>
        /// <param name="name">Cookie 名称</param>
        /// <param name="value">Cookie 值</param>
        /// <returns>当前 CookieManager 实例（用于链式调用）</returns>
        /// <exception cref="ArgumentNullException">如果名称为空</exception>
        public CookieManager SetCookie(string name, string value)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentNullException(nameof(name));
            lock (_cookieLock)
            {
                if (value == "deleted")
                    _cookies.Remove(name);
                else if (value != "")
                    _cookies[name] = value;
            }

            return this;
        }
        /// <summary>
        /// 批量设置 Cookie（通过字典）
        /// </summary>
        /// <param name="cookies">包含 Cookie 名称和值的字典</param>
        /// <returns>当前 CookieManager 实例（用于链式调用）</returns>
        public CookieManager SetCookie(Dictionary<string, string> cookies)
        {
            if (cookies == null)
                return this;

            foreach (var cookie in cookies)
            {
                SetCookie(cookie.Key, cookie.Value);
            }
            return this;
        }
        /// <summary>
        /// 批量设置 Cookie（通过 Cookie 字符串）
        /// </summary>
        /// <param name="cookieString">Cookie 字符串，格式为key1=value1; key2=value2</param>
        /// <returns>当前 CookieManager 实例（用于链式调用）</returns>
        public CookieManager SetCookie(string cookieString)
        {
            if (string.IsNullOrWhiteSpace(cookieString))
                return this;

            var cookies = cookieString.Split(';')
                .Select(c => c.Trim())
                .Where(c => !string.IsNullOrEmpty(c))
                .Select(c =>
                {
                    var separatorIndex = c.IndexOf('=');
                    if (separatorIndex > 0)
                    {
                        var name = c.Substring(0, separatorIndex).Trim();
                        var value = separatorIndex < c.Length - 1
                            ? c.Substring(separatorIndex + 1).Trim()
                            : string.Empty;
                        return (Name: name, Value: value);
                    }
                    return (Name: c, Value: string.Empty);
                });

            foreach (var cookie in cookies)
            {
                SetCookie(cookie.Name, cookie.Value);
            }

            return this;
        }
        /// <summary>
        /// 从 CoreWebView2CookieManager 导入所有 Cookie
        /// </summary>
        /// <param name="webViewCookieManager">CoreWebView2CookieManager 实例</param>
        /// <returns>导入 Cookie 后的 CookieManager 实例（用于链式调用）</returns>
        /// <exception cref="ArgumentNullException">如果 webViewCookieManager 为空</exception>
        /// <exception cref="NotSupportedException">如果 webViewCookieManager 不支持 GetCookiesAsync 方法</exception>
        public async Task ImportFromWebView2Async(object webViewCookieManager)
        {
            if (webViewCookieManager == null)
                throw new ArgumentNullException(nameof(webViewCookieManager));

            // 使用反射获取 GetCookiesAsync 方法
            var getCookiesMethod = webViewCookieManager.GetType().GetMethod("GetCookiesAsync", new Type[] { typeof(string) });
            if (getCookiesMethod == null)
                throw new NotSupportedException("传入的 webViewCookieManager 不支持 GetCookiesAsync 方法");

            dynamic cookies = await (dynamic)getCookiesMethod.Invoke(webViewCookieManager, new object[] { null });
            foreach (object cookie in cookies)
            {
                SetCookie(cookie.GetType().GetProperty("Name")?.GetValue(cookie)?.ToString(),
                          cookie.GetType().GetProperty("Value")?.GetValue(cookie)?.ToString());
            }
        }
        /// <summary>
        /// 导出所有 Cookie 到 CoreWebView2CookieManager
        /// </summary>
        /// <param name="webViewCookieManager">CoreWebView2CookieManager 实例</param>
        /// <returns>导出 Cookie 后的 CookieManager 实例（用于链式调用）</returns>
        /// <exception cref="ArgumentNullException">如果 webViewCookieManager 为空</exception>
        /// <exception cref="NotSupportedException">如果 webViewCookieManager 不支持 CreateCookie 或 AddOrUpdateCookie 方法</exception>
        public async Task ExportToWebView2Async(object webViewCookieManager)
        {
            if (webViewCookieManager == null)
                throw new ArgumentNullException(nameof(webViewCookieManager));

            KeyValuePair<string, string>[] snapshot;
            lock (_cookieLock)
            {
                snapshot = _cookies.ToArray();
            }

            foreach (var kv in snapshot)
            {
                // 使用 CreateCookie 创建 Cookie 实例，然后 AddOrUpdateCookie 添加到管理器
                // 使用反射调用 CreateCookie 方法
                var createCookieMethod = webViewCookieManager.GetType().GetMethod("CreateCookie", new Type[] { typeof(string), typeof(string), typeof(string), typeof(string) });
                if (createCookieMethod == null)
                    throw new NotSupportedException("传入的 webViewCookieManager 不支持 CreateCookie 方法");

                var cookie = createCookieMethod.Invoke(webViewCookieManager, new object[] { kv.Key, kv.Value, null, null });
                // 使用反射调用 AddOrUpdateCookie 方法
                var addOrUpdateCookieMethod = webViewCookieManager.GetType().GetMethod("AddOrUpdateCookie", new Type[] { cookie.GetType() });
                if (addOrUpdateCookieMethod == null)
                    throw new NotSupportedException("传入的 webViewCookieManager 不支持 AddOrUpdateCookie 方法");

                addOrUpdateCookieMethod.Invoke(webViewCookieManager, new object[] { cookie });
            }
        }
        /// <summary>
        /// 获取指定 Cookie 的值
        /// </summary>
        /// <param name="name">Cookie 名称</param>
        /// <returns>Cookie 值（如果存在）；否则为空字符串</returns>
        /// <exception cref="ArgumentNullException">如果 name 为空</exception>
        public string GetCookieValue(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentNullException(nameof(name));

            lock (_cookieLock)
            {
                _cookies.TryGetValue(name, out string value);
                return value;
            }
        }

        /// <summary>
        /// 检查指定 Cookie 是否存在
        /// </summary>
        /// <param name="name">Cookie 名称</param>
        /// <returns>如果 Cookie 存在则为 true；否则为 false</returns>
        /// <exception cref="ArgumentNullException">如果 name 为空</exception>
        public bool HasCookie(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentNullException(nameof(name));

            lock (_cookieLock)
            {
                return _cookies.ContainsKey(name);
            }
        }

        /// <summary>
        /// 获取所有 Cookie 的字典副本
        /// </summary>
        /// <returns>包含所有 Cookie 键值对的字典副本</returns>
        public Dictionary<string, string> GetAllCookies()
        {
            lock (_cookieLock)
            {
                return new Dictionary<string, string>(_cookies);
            }
        }

        /// <summary>
        /// 获取 Cookie 字符串（URL 编码）
        /// </summary>
        /// <returns>格式化的 Cookie 字符串，格式为 key1=value1; key2=value2</returns>
        public string GetCookieString()
        {
            KeyValuePair<string, string>[] snapshot;
            lock (_cookieLock)
            {
                snapshot = _cookies.ToArray();
            }
            return string.Join("; ", snapshot.Select(kv =>
                $"{WebUtility.UrlEncode(kv.Key)}={WebUtility.UrlEncode(kv.Value)}"));
        }

        /// <summary>
        /// 获取原始 Cookie 字符串（无编码）
        /// </summary>
        /// <returns>格式化的 Cookie 字符串，格式为 key1=value1; key2=value2</returns>
        public string GetRawCookieString()
        {
            KeyValuePair<string, string>[] snapshot;
            lock (_cookieLock)
            {
                snapshot = _cookies.ToArray();
            }
            return string.Join("; ", snapshot.Select(kv => $"{kv.Key}={kv.Value}"));
        }

        /// <summary>
        /// 删除指定 Cookie
        /// </summary>
        /// <param name="name">Cookie 名称</param>
        /// <returns>当前 CookieManager 实例（用于链式调用）</returns>
        /// <exception cref="ArgumentNullException">如果 name 为空</exception>
        public CookieManager RemoveCookie(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentNullException(nameof(name));

            if (!string.IsNullOrEmpty(name))
            {
                lock (_cookieLock)
                {
                    _cookies.Remove(name);
                }
            }
            return this;
        }

        /// <summary>
        /// 应用一条 Set-Cookie 格式的字符串（取第一个分号前的名称=值）
        /// </summary>
        /// <param name="setCookieHeader">Set-Cookie 头值，例如 name=value; Path=/; Expires=...; HttpOnly</param>
        /// <returns>当前 CookieManager 实例（用于链式调用）</returns>
        public CookieManager SetCookieFromSetCookie(string setCookieHeader)
        {
            if (string.IsNullOrWhiteSpace(setCookieHeader))
                return this;

            var firstSemicolon = setCookieHeader.IndexOf(';');
            var pair = firstSemicolon >= 0 ? setCookieHeader.Substring(0, firstSemicolon) : setCookieHeader;
            var separatorIndex = pair.IndexOf('=');
            if (separatorIndex <= 0)
                return this;

            var name = pair.Substring(0, separatorIndex).Trim();
            var value = pair.Substring(separatorIndex + 1).Trim();
            if (string.IsNullOrEmpty(name))
                return this;

            var isDeletion = value == "deleted" || IsSetCookieDeletion(setCookieHeader);
            lock (_cookieLock)
            {
                if (isDeletion)
                    _cookies.Remove(name);
                else
                    _cookies[name] = value;
            }
            return this;
        }

        /// <summary>
        /// 判断 Set-Cookie 是否表示删除（Max-Age&lt;=0 或 Expires 已过期）
        /// </summary>
        private static bool IsSetCookieDeletion(string setCookie)
        {
            var parts = setCookie.Split(';');
            for (int i = 1; i < parts.Length; i++)
            {
                var part = parts[i].Trim();
                if (part.StartsWith("Max-Age=", StringComparison.OrdinalIgnoreCase))
                {
                    var raw = part.Substring("Max-Age=".Length).Trim();
                    if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                        && seconds <= 0)
                        return true;
                }
                else if (part.StartsWith("Expires=", StringComparison.OrdinalIgnoreCase))
                {
                    var raw = part.Substring("Expires=".Length).Trim();
                    if (DateTime.TryParse(raw, CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var expires)
                        && expires <= DateTime.UtcNow)
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 清空所有 Cookie
        /// </summary>
        /// <returns>当前 CookieManager 实例（用于链式调用）</returns>
        public CookieManager ClearCookies()
        {
            lock (_cookieLock)
            {
                _cookies.Clear();
            }
            return this;
        }
    }
}
