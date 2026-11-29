using System.Text;
using WodToolKit.Encode;
using WodToolKit.Http;

namespace WodToolkit.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static async Task<int> Main(string[] args)
    {
        bool integration = args.Contains("--integration");

        await Run("GCM 往返（ASCII/中文/空串）", () =>
        {
            const string key = "0123456789abcdef0123456789abcdef";
            foreach (string text in new[] { "Hello", "你好，世界", string.Empty })
            {
                string encrypted = AesCrypt.EncryptGcm(text, key);
                string decrypted = AesCrypt.DecryptGcm(encrypted, key);
                Check.Equal(text, decrypted, "GCM 解密结果不一致");
            }
            return Task.CompletedTask;
        });

        await Run("GCM 输出格式 nonce(12)+密文+tag(16)", () =>
        {
            const string key = "0123456789abcdef0123456789abcdef";
            const string text = "payload";
            string encrypted = AesCrypt.EncryptGcm(text, key);
            int expected = 12 + Encoding.UTF8.GetByteCount(text) + 16;
            Check.Equal(expected, Convert.FromBase64String(encrypted).Length, "GCM 密文长度不符");
            return Task.CompletedTask;
        });

        await Run("GCM nonce 随机（两次密文不同）", () =>
        {
            const string key = "0123456789abcdef0123456789abcdef";
            string a = AesCrypt.EncryptGcm("same", key);
            string b = AesCrypt.EncryptGcm("same", key);
            Check.True(a != b, "两次 GCM 加密结果不应相同");
            return Task.CompletedTask;
        });

        await Run("GCM 篡改检测", () =>
        {
            const string key = "0123456789abcdef0123456789abcdef";
            string encrypted = AesCrypt.EncryptGcm("secret", key);
            byte[] data = Convert.FromBase64String(encrypted);
            data[data.Length - 1] ^= 0xFF;
            string tampered = Convert.ToBase64String(data);
            Check.Throws<System.Security.Cryptography.CryptographicException>(
                () => AesCrypt.DecryptGcm(tampered, key), "篡改数据应认证失败");
            return Task.CompletedTask;
        });

        await Run("GCM 错误密钥", () =>
        {
            string encrypted = AesCrypt.EncryptGcm("secret", "0123456789abcdef0123456789abcdef");
            Check.Throws<System.Security.Cryptography.CryptographicException>(
                () => AesCrypt.DecryptGcm(encrypted, "ffffffffffffffffffffffffffffffff"), "错误密钥应认证失败");
            return Task.CompletedTask;
        });

        await Run("GCM 密钥长度校验", () =>
        {
            Check.Throws<ArgumentException>(() => AesCrypt.EncryptGcm("x", "short"), "密钥非 32 字节应抛异常");
            Check.Throws<ArgumentException>(() => AesCrypt.DecryptGcm("AAAA", "short"), "密钥非 32 字节应抛异常");
            return Task.CompletedTask;
        });

        await Run("Cookie 应用 Set-Cookie：正常/过期/Max-Age/deleted/非法/空值", () =>
        {
            var manager = new CookieManager();
            CookieManager returned = manager.SetCookieFromSetCookie("a=1; Path=/; HttpOnly");
            Check.True(ReferenceEquals(manager, returned), "应返回自身以支持链式调用");
            Check.Equal("1", manager.GetCookieValue("a"), "正常 Cookie 未保存");

            manager.SetCookieFromSetCookie("b=2; Expires=Thu, 01 Jan 1970 00:00:00 GMT");
            Check.True(!manager.HasCookie("b"), "过期 Cookie 应被移除");

            manager.SetCookieFromSetCookie("c=3; Max-Age=0");
            Check.True(!manager.HasCookie("c"), "Max-Age<=0 应被移除");

            manager.SetCookie("d", "old");
            manager.SetCookieFromSetCookie("d=deleted; Path=/");
            Check.True(!manager.HasCookie("d"), "deleted 值应被移除");

            manager.SetCookieFromSetCookie("garbage-without-equals");
            manager.SetCookieFromSetCookie("=x");
            manager.SetCookieFromSetCookie("   ");
            Check.True(!manager.HasCookie("garbage-without-equals"), "非法输入应静默忽略");

            manager.SetCookieFromSetCookie("e=; Path=/");
            Check.True(manager.HasCookie("e"), "空值 Cookie 按需求应保存");
            Check.Equal(string.Empty, manager.GetCookieValue("e"), "空值 Cookie 值应为空串");
            return Task.CompletedTask;
        });

        await Run("HTTP 响应头逐条保真（RawResponseHeaders/RawSetCookieHeaders）", async () =>
        {
            using var server = new LocalHttpServer();
            var request = new HttpRequestClass();
            request.Open(server.BaseUrl + "/protected", HttpMethod.Get).Send();
            HttpResponseData response = request.GetResponse();

            Check.Equal(200, response.StatusCode, "状态码不符");
            Check.Equal(2, response.RawSetCookieHeaders.Count, "Set-Cookie 条数不符");
            Check.Equal("session=srv123; Path=/", response.RawSetCookieHeaders[0], "第一条 Set-Cookie 不符");
            Check.Equal("theme=dark; Path=/", response.RawSetCookieHeaders[1], "第二条 Set-Cookie 不符");

            Check.Equal("session=srv123; Path=/; theme=dark; Path=/",
                response.ResponseHeadersArray["Set-Cookie"], "旧 ResponseHeadersArray 合并格式被改变");

            int multiCount = 0;
            foreach (var header in response.RawResponseHeaders)
            {
                if (header.Key.Equals("X-Multi", StringComparison.OrdinalIgnoreCase))
                    multiCount++;
            }
            Check.Equal(2, multiCount, "重复响应头未逐条保留");
        });

        await Run("README 示例回归", async () =>
        {
            await ReadmeTests.RunAsync();
        });

        await Run("WebSocket 帧编解码/分片/事件", () =>
        {
            return WebSocketTests.RunAsync();
        });

        if (integration)
        {
            await Run("WebSocket 真实连接（集成）", async () =>
            {
                string? url = Environment.GetEnvironmentVariable("WOD_WS_TEST_URL");
                if (string.IsNullOrWhiteSpace(url))
                {
                    Console.WriteLine("  (集成测试已跳过：未设置 WOD_WS_TEST_URL)");
                    return;
                }

                using var client = new WodToolKit.WebSocket.WebSocketClient();
                await client.ConnectAsync(url);
                Check.Equal(WodToolKit.WebSocket.WebSocketClientState.Open, client.State, "连接状态异常");
                await client.CloseAsync();
            });
        }
        else
        {
            Console.WriteLine("[SKIP] WebSocket 真实连接（集成）：默认跳过，使用 --integration 且设置 WOD_WS_TEST_URL 启用");
        }

        Console.WriteLine();
        Console.WriteLine($"测试完成：通过 {_passed}，失败 {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static async Task Run(string name, Func<Task> test)
    {
        try
        {
            await test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }
}
