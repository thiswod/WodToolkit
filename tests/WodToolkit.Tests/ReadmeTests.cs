using System.Text;
using Jint;
using WodToolKit.Encode;
using WodToolKit.Http;
using WodToolKit.Json;
using WodToolKit.Script;
using WodToolKit.Cache;
using WodToolKit.src.Common;
using WodToolKit.src.Thread;

namespace WodToolkit.Tests;

internal static class ReadmeTests
{
    internal static async Task RunAsync()
    {
        using var server = new LocalHttpServer();
        string baseUrl = server.BaseUrl;

        // 1. GET
        var httpRequest = new HttpRequestClass();
        httpRequest.Open(baseUrl + "/get", HttpMethod.Get).Send();
        HttpResponseData responseData = httpRequest.GetResponse();
        Check.Equal(200, responseData.StatusCode, "README GET 状态码");
        Check.True(responseData.Body.Contains("\"ok\":true"), "README GET 响应体");
        Check.True(responseData.ResponseHeaders.Length > 0, "README GET 响应头");

        // 2. 带查询参数的 GET
        var getWithParams = new HttpRequestClass();
        getWithParams.Open(baseUrl + "/search?keyword=test&page=1", HttpMethod.Get).Send();
        HttpResponseData searchResponse = getWithParams.GetResponse();
        Check.Equal(200, searchResponse.StatusCode, "README 查询参数 GET");

        // 3. POST 表单
        var postRequest = new HttpRequestClass();
        var formData = new Dictionary<string, string>
        {
            { "username", "admin" },
            { "password", "password123" }
        };
        postRequest.Open(baseUrl + "/login", HttpMethod.Post).Send(formData);
        HttpResponseData loginResponse = postRequest.GetResponse();
        Check.Equal(200, loginResponse.StatusCode, "README POST 表单");

        // 4. POST JSON（匿名对象）
        var jsonRequest = new HttpRequestClass();
        jsonRequest.Open(baseUrl + "/users", HttpMethod.Post).Send(new
        {
            name = "测试",
            age = 25,
        });
        HttpResponseData userResponse = jsonRequest.GetResponse();
        Check.Equal(200, userResponse.StatusCode, "README POST JSON");

        // 5. 异步请求
        var asyncRequest = new HttpRequestClass();
        asyncRequest.SetTimeout(30);
        asyncRequest.SetUserAgent("Mozilla/5.0 WodToolKit");
        using (var asyncCts = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        {
            await asyncRequest.Open(baseUrl + "/get", HttpMethod.Get).SendAsync(null, asyncCts.Token);
        }
        HttpResponseData asyncResponse = asyncRequest.GetResponse();
        Check.Equal(200, asyncResponse.StatusCode, "README 异步请求");

        // 6. Cookie 管理请求
        var cookieRequest = new HttpRequestClass();
        cookieRequest.SetCookieString("session=abc123; user=admin");
        cookieRequest.Open(baseUrl + "/protected", HttpMethod.Get).Send();
        HttpResponseData cookieResponse = cookieRequest.GetResponse();
        Check.Equal(200, cookieResponse.StatusCode, "README Cookie 请求");
        Check.True(!string.IsNullOrEmpty(cookieResponse.Cookie), "README 响应 Cookie 为空");

        // 7. 代理设置/取消
        var request = new HttpRequestClass();
        request.SetProxy("http://proxy.example.com:8080");
        request.RemoveProxy();
        request.Open(baseUrl + "/get", HttpMethod.Get).Send();
        Check.Equal(200, request.GetResponse().StatusCode, "README RemoveProxy 后直连");

        // 8. 临时请求头
        var tempHeaderRequest = new HttpRequestClass();
        tempHeaderRequest.SetTemporaryHeader("X-Custom-Header", "custom-value")
            .SetTemporaryHeader("Authorization", "Bearer token")
            .Open(baseUrl + "/get", HttpMethod.Get)
            .Send();
        Check.Equal(200, tempHeaderRequest.GetResponse().StatusCode, "README 临时请求头");

        // 9. CookieManager 示例
        var cookieManager = new CookieManager();
        cookieManager.SetCookie("sessionId", "abc123");
        cookieManager.SetCookie("userId", "user123");
        string cookieString = cookieManager.GetCookieString();
        Check.True(cookieString.Contains("sessionId=abc123"), "README CookieManager.GetCookieString");
        Check.Equal("abc123", cookieManager.GetCookieValue("sessionId"), "README CookieManager.GetCookieValue");

        // 10. 缓存
        using (var cache = new TempCache<string, string>(TimeSpan.FromSeconds(30), 300))
        {
            cache.Set("key1", "value1");
            cache.Set("key2", "value2", 60);
            Check.True(cache.TryGetValue("key1", out string value), "README 缓存 TryGetValue");
            Check.Equal("value1", value, "README 缓存值");
            cache.Remove("key2");
        }

        // 11. 线程池
        using (var threadPool = new SimpleThreadPool(4))
        {
            int counter = 0;
            for (int i = 0; i < 10; i++)
            {
                threadPool.QueueTask(() => Interlocked.Increment(ref counter));
            }
            threadPool.Wait();
            Check.Equal(10, counter, "README 线程池任务数");
        }

        // 12. JSON
        dynamic result = EasyJson.ParseJsonToDynamic("{\"name\": \"Example\", \"value\": 42}");
        Check.Equal("Example", (string)result.name, "README JSON 动态解析");
        Check.True(EasyJson.IsValidJson("{\"key\": \"value\"}"), "README JSON 校验");
        int[] numbers = EasyJson.ParseJsonArray<int>("[1, 2, 3, 4, 5]");
        Check.Equal(5, numbers.Length, "README JSON 数组解析");
        List<object> list = EasyJson.ParseAnyJsonArray("[1, 2, 3]");
        Check.Equal(3, list.Count, "README JSON 动态数组解析");

        // 13. AES（注意：README 中的 new AesCrypt() 为既有笔误，AesCrypt 是静态类；此处验证正确 API）
        const string plainText = "Hello, World!";
        const string key = "0123456789abcdef0123456789abcdef";
        string encrypted = AesCrypt.Encrypt(plainText, key);
        string decrypted = AesCrypt.Decrypt(encrypted, key);
        Check.Equal(plainText, decrypted, "README AES 往返");

        // 14. 通用工具
        byte[] fileBytes = Encoding.UTF8.GetBytes("image");
        string base64FromBytes = Common.Base64Encode(fileBytes);
        Check.True(base64FromBytes.Length > 0, "README Base64 编码");
        string base64FromText = Common.Base64Encode("Hello World", null);
        Check.True(base64FromText.Length > 0, "README Base64 文本编码");
        string hex = Common.Generate(32, true);
        Check.Equal(32, hex.Length, "README 随机 Hex");
        string zodiac = Common.getChineseZodiac(2024);
        Check.True(!string.IsNullOrEmpty(zodiac), "README 生肖");
        string ext = Common.GetFileExtension("document.pdf");
        Check.Equal("pdf", ext, "README 扩展名");
        string randomStr = Common.GetRandomString(10);
        Check.Equal(10, randomStr.Length, "README 随机字符串");

        // 15. 身份证
        const string idCard = "110101199001011234";
        _ = IDCard.IsIdCard(idCard);
        _ = IDCard.GetCardAddress(idCard);
        _ = IDCard.GetGender(idCard);

        // 16. JintRunner（纯 .NET，无需 Node.js）
        using (var jintRunner = new JintRunner())
        {
            var syncResult = jintRunner.ExecuteScript("console.log('同步执行', '多参数'); 1 + 1;");
            Check.True(syncResult.Success, "README Jint 同步执行失败: " + syncResult.Error);
            Check.True(syncResult.Output.Contains("同步执行 多参数"),
                "README Jint 控制台输出: [" + syncResult.Output + "]");

            var evalResult = jintRunner.Evaluate("2 + 3 * 4");
            Check.Equal(14d, evalResult.AsNumber(), "README Jint Evaluate");
        }
    }
}
