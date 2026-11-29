# WodToolKit

[English Version](docs/README_EN.md) | 中文版本

轻量级.NET工具库，提供各类常用功能的封装，旨在简化开发工作，提高开发效率。已实现HTTP请求处理、Cookie管理、JSON解析、内存缓存、线程池、AES加密、JavaScript执行、身份证验证等功能。

## 功能特性

- **HTTP请求处理**：简化HTTP客户端操作，支持各种HTTP方法和请求配置，支持HTTP/HTTPS和SOCKS4/SOCKS5代理，支持同步与真异步请求（可传入 CancellationToken），响应头逐条保真（`RawResponseHeaders` / `RawSetCookieHeaders`）
- **WebSocket客户端**：手写 RFC6455 实现，支持 SOCKS4/SOCKS5 代理、自定义握手头（Cookie/User-Agent/Origin/Authorization）、分片收发、自动回 Pong、Close 事件
- **Cookie管理**：完整的Cookie管理功能，支持添加、获取、删除和批量操作，支持直接应用 Set-Cookie 字符串，支持导入/导出WebView2 Cookie，线程安全，可在并发请求中共享
- **JSON解析**：灵活的JSON序列化和反序列化，支持动态类型和自定义类型，支持JSON验证、数组解析、DateTime转换
- **URL工具**：URL参数处理、排序和转换工具
- **AES加密**：安全的AES加密和解密功能，支持多种加密模式和填充方式，并提供 AES-GCM 认证加密（`EncryptGcm` / `DecryptGcm`）
- **内存缓存**：基于内存的临时缓存实现，支持TTL设置和自动清理
- **线程池管理**：简单高效的线程池实现，支持任务队列和任务等待
- **JavaScript执行**：支持两种执行方式，JintRunner（纯.NET实现，无需Node.js）和NodeJsRunner（需要Node.js），支持代码字符串和文件执行、方法调用、变量管理、函数调用、控制台输出捕获等丰富功能
- **身份证验证**：提供中国身份证号码验证、地址提取、性别识别等功能，支持18位身份证号码的完整校验
- **OCR 识别（可选集成）**：集成 UmiOCR（需自备并启动 Umi-OCR 服务），支持图片与文档文字识别，提供图片 OCR（`OCR`）与文档 OCR（`Doc`），可配置识别语言、输出格式、角度检测、忽略区域等参数，并提供同步与异步 API
- **Base64 编码**：提供文件、字节数组、字符串等多种数据格式的 Base64 编码功能
- **通用工具**：随机Hex生成、生肖查询、文件扩展名提取、随机字符串生成等工具方法
- **临时请求头**：支持临时请求头设置（仅对单次请求有效）
- **.NET Standard 2.1兼容**：支持.NET Core、.NET Framework和其他兼容平台
- **模块化设计**：各功能模块相互独立，便于扩展和维护
- **持续更新**：计划逐步添加更多常用功能模块

## 安装

通过NuGet包管理器安装：

```powershell
Install-Package WodToolKit
```

或者使用.NET CLI：

```powershell
dotnet add package WodToolKit
```

## 快速开始

### 内存缓存示例

```csharp
using WodToolKit.Cache;

// 创建临时缓存实例（每30秒清理一次，默认TTL为300秒）
var cache = new TempCache<string, string>(TimeSpan.FromSeconds(30), 300);

// 设置缓存项
cache.Set("key1", "value1");
cache.Set("key2", "value2", 60); // 自定义TTL为60秒

// 获取缓存项
if (cache.TryGetValue("key1", out string value))
{
    Console.WriteLine($"缓存值: {value}");
}

// 移除缓存项
cache.Remove("key2");

// 清空缓存
// cache.Clear();

// 使用完毕后释放资源
// cache.Dispose();
```

### 线程池使用示例

```csharp
using WodToolKit.src.Thread;

// 创建线程池（4个工作线程）
var threadPool = new SimpleThreadPool(4);

// 添加任务到线程池
for (int i = 0; i < 10; i++)
{
    int taskId = i;
    threadPool.QueueTask(() => {
        Console.WriteLine($"执行任务 {taskId}, 线程ID: {System.Threading.Thread.CurrentThread.ManagedThreadId}");
        System.Threading.Thread.Sleep(100); // 模拟工作
    });
}

// 等待所有任务完成
threadPool.Wait();

// 释放线程池资源
threadPool.Dispose();

Console.WriteLine("所有任务执行完毕");
```

### HTTP请求示例

```csharp
using WodToolKit.Http;
using System.Net;
using System.Collections.Generic;

// 1. 发送GET请求
var httpRequest = new HttpRequestClass();
httpRequest.Open("https://api.example.com/data", HttpMethod.Get).Send();
var responseData = httpRequest.GetResponse();

// 处理响应
if (responseData.StatusCode == 200)
{
    Console.WriteLine(responseData.Body); // 响应内容
    Console.WriteLine(responseData.StatusCode); // 状态码
    Console.WriteLine(responseData.ResponseHeaders); // 响应头

    // 逐条保真的响应头（旧属性 ResponseHeaders / ResponseHeadersArray 输出保持不变）
    foreach (var header in responseData.RawResponseHeaders)
    {
        Console.WriteLine($"{header.Key}: {header.Value}");
    }
    foreach (string setCookie in responseData.RawSetCookieHeaders)
    {
        Console.WriteLine($"Set-Cookie: {setCookie}");
    }
}

// 2. 发送带查询参数的GET请求
var getWithParams = new HttpRequestClass();
getWithParams.Open("https://api.example.com/search?keyword=test&page=1", HttpMethod.Get).Send();
var searchResponse = getWithParams.GetResponse();

// 3. 发送POST请求（表单数据）
var postRequest = new HttpRequestClass();
// 创建表单数据
var formData = new Dictionary<string, string>
{
    { "username", "admin" },
    { "password", "password123" }
};
// 发送POST请求
postRequest.Open("https://api.example.com/login", HttpMethod.Post).Send(formData);
var loginResponse = postRequest.GetResponse();

// 4. 发送JSON数据的POST请求
var jsonRequest = new HttpRequestClass();
// 直接使用匿名对象发送JSON请求（会自动设置Content-Type为application/json）
// 发送请求
jsonRequest.Open("https://api.example.com/users", HttpMethod.Post).Send(new 
{
    name = "测试",
    age = 25,
});
var userResponse = jsonRequest.GetResponse();

// 5. 发送异步请求示例（真异步，支持 CancellationToken）
var asyncRequest = new HttpRequestClass();
// 设置超时时间
asyncRequest.SetTimeout(30); // 30秒
// 设置UserAgent
asyncRequest.SetUserAgent("Mozilla/5.0 WodToolKit");
// 异步发送请求；取消或超时会返回 StatusCode=0 的错误响应，不会抛出异常
using var asyncCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
await asyncRequest.Open("https://api.example.com/data", HttpMethod.Get).SendAsync(null, asyncCts.Token);
var asyncResponse = asyncRequest.GetResponse();

// 6. 使用Cookie管理器的请求
var cookieRequest = new HttpRequestClass();
// 设置Cookie
cookieRequest.SetCookieString("session=abc123; user=admin");
// 发送请求，会自动带上设置的Cookie
cookieRequest.Open("https://api.example.com/protected", HttpMethod.Get).Send();
var cookieResponse = cookieRequest.GetResponse();
// 获取响应中的Cookie
string cookies = cookieResponse.Cookie;
Console.WriteLine(cookies);

// 7. 使用HTTP代理的请求
var httpProxyRequest = new HttpRequestClass();
// 设置HTTP代理（原有方法，保持向后兼容）
httpProxyRequest.SetProxy("http://proxy.example.com:8080", "username", "password");
httpProxyRequest.Open("https://api.example.com/data", HttpMethod.Get).Send();
var httpProxyResponse = httpProxyRequest.GetResponse();

// 8. 使用SOCKS5代理的请求
var socks5Request = new HttpRequestClass();
// 设置SOCKS5代理（新方法，支持所有代理类型）
socks5Request.SetProxy(ProxyType.Socks5, "proxy.example.com", 1080, "username", "password");
socks5Request.Open("https://api.example.com/data", HttpMethod.Get).Send();
var socks5Response = socks5Request.GetResponse();

// 9. 使用SOCKS4代理的请求
var socks4Request = new HttpRequestClass();
// 设置SOCKS4代理（无需用户名密码）
socks4Request.SetProxy(ProxyType.Socks4, "proxy.example.com", 1080);
socks4Request.Open("https://api.example.com/data", HttpMethod.Get).Send();
var socks4Response = socks4Request.GetResponse();

// 10. 使用HTTP代理（通过新方法）
var httpProxyRequest2 = new HttpRequestClass();
// 新方法也支持HTTP代理
httpProxyRequest2.SetProxy(ProxyType.Http, "proxy.example.com", 8080, "username", "password");
httpProxyRequest2.Open("https://api.example.com/data", HttpMethod.Get).Send();
var httpProxyResponse2 = httpProxyRequest2.GetResponse();

// 11. 取消代理设置
var request = new HttpRequestClass();
request.SetProxy("http://proxy.example.com:8080"); // 设置代理
request.RemoveProxy(); // 取消代理，后续请求将直连
request.Open("https://api.example.com/data", HttpMethod.Get).Send();
```

### WebSocket 客户端示例

```csharp
using WodToolKit.Http;       // ProxyType
using WodToolKit.WebSocket;

var ws = new WebSocketClient();
var options = new WebSocketClientOptions
{
    HandshakeTimeout = TimeSpan.FromSeconds(15),
    // 可选：走 SOCKS5 代理（也支持 ProxyType.Socks4；HTTP 代理不支持）
    ProxyType = ProxyType.Socks5,
    ProxyHost = "127.0.0.1",
    ProxyPort = 1080,
    // 可选：代理认证
    // ProxyUsername = "user",
    // ProxyPassword = "pass",
};

// 握手自定义头：Cookie、User-Agent、Origin、授权头等
options.Headers["Cookie"] = "session=abc123";
options.Headers["User-Agent"] = "Mozilla/5.0 WodToolKit";
options.Headers["Origin"] = "https://example.com";
options.Headers["Authorization"] = "Bearer token";

// 收到 Close 帧时触发（不会自动关闭底层连接）
ws.Closed += (sender, e) => Console.WriteLine($"收到关闭帧: {e.StatusCode} {e.Reason}");

await ws.ConnectAsync("wss://example.com/ws", options);

// 发送文本/二进制
await ws.SendTextAsync("hello");
await ws.SendBinaryAsync(new byte[] { 1, 2, 3 });

// 方式一：逐帧读取（Ping 自动回 Pong）
var frame = await ws.ReceiveFrameAsync();
Console.WriteLine($"opcode={frame.OpCode}, fin={frame.Fin}, payload={frame.PayloadLength}");

// 方式二：读取完整消息（自动重组分片；收到 Close 时返回 null）
var message = await ws.ReceiveMessageAsync();
Console.WriteLine(message?.Text);

// 主动关闭
await ws.CloseAsync();
ws.Dispose();
```

> 设计说明：传输层心跳与自动重连由调用方的应用层协议负责，本模块刻意不内置。

### Cookie管理示例

```csharp
using WodToolKit.Http;

// 创建Cookie管理器
var cookieManager = new CookieManager();

// 设置Cookie
cookieManager.SetCookie("sessionId", "abc123");
cookieManager.SetCookie("userId", "user123");

// 获取Cookie字符串
string cookieString = cookieManager.GetCookieString();
Console.WriteLine(cookieString);

// 获取单个Cookie
string sessionId = cookieManager.GetCookieValue("sessionId");

// 应用服务端返回的一条 Set-Cookie（deleted / 过期 / Max-Age<=0 会被移除）
cookieManager.SetCookieFromSetCookie("session=abc123; Path=/; HttpOnly; Max-Age=3600");
```

### JSON解析示例

```csharp
using WodToolKit.Json;

// 1. 解析JSON字符串为动态对象
string json = "{\"name\": \"Example\", \"value\": 42}";
dynamic result = EasyJson.ParseJsonToDynamic(json);
Console.WriteLine(result.name); // 输出: Example
Console.WriteLine(result.value); // 输出: 42

// 2. 验证字符串是否为有效的JSON格式
bool isValid = EasyJson.IsValidJson("{\"key\": \"value\"}");
Console.WriteLine($"是否为有效JSON: {isValid}"); // 输出: True

// 3. 解析JSON数组为指定类型的数组
string jsonArray = "[1, 2, 3, 4, 5]";
int[] numbers = EasyJson.ParseJsonArray<int>(jsonArray);

// 4. 解析JSON数组为动态列表
List<object> list = EasyJson.ParseAnyJsonArray(jsonArray);

// 5. 解析为强类型对象（支持自定义类型和DateTime转换）
var obj = EasyJson.ParseJsonObject<MyClass>(json);
```

### AES加密示例

```csharp
using WodToolKit.Encode;

// AesCrypt 为静态类，直接调用静态方法
// 加密字符串
string plainText = "Hello, World!";
// 密钥必须是 32 字节（UTF8 编码后）
string key = "YourSecretKey1234567890123456789";
string encrypted = AesCrypt.Encrypt(plainText, key);
Console.WriteLine($"加密后: {encrypted}");

// 解密字符串
string decrypted = AesCrypt.Decrypt(encrypted, key);
Console.WriteLine($"解密后: {decrypted}");

// AES-GCM 认证加密（密钥必须显式传入且为 32 字节；输出 nonce(12)+密文+tag(16) 的 Base64）
string key32 = "0123456789abcdef0123456789abcdef";
string secure = AesCrypt.EncryptGcm("敏感数据", key32);
string plain = AesCrypt.DecryptGcm(secure, key32); // 数据被篡改会抛 CryptographicException
```

### JavaScript执行与方法调用示例

WodToolKit 提供了两种 JavaScript 执行器：`NodeJsRunner`（需要 Node.js）和 `JintRunner`（纯 .NET 实现，无需 Node.js）。

#### 方式一：使用 JintRunner（推荐，无需 Node.js）

```csharp
using WodToolKit.Script;

// 创建 Jint 执行器（纯 .NET 实现，无需安装 Node.js）
using (var jintRunner = new JintRunner())
{
    // 1. 基本的JavaScript代码执行
    var result = await jintRunner.ExecuteScriptAsync(@"
        function test() {
            console.log('Hello from Jint!');
            return 42;
        }
        
        test();");
    
    Console.WriteLine($"成功: {result.Success}");
    Console.WriteLine($"输出: {result.Output}"); // 输出: Hello from Jint!
    
    // 2. 执行 JavaScript 文件
    var fileResult = await jintRunner.ExecuteScriptFileAsync("./test_script.js");
    Console.WriteLine($"文件执行结果: {fileResult.Output}");
    
    // 3. 调用 JavaScript 文件中的方法
    var addResult = await jintRunner.CallMethodAsync("./test_script.js", "add", 5, 3);
    if (addResult.Success)
    {
        int sum = jintRunner.GetResult<int>(addResult);
        Console.WriteLine($"5 + 3 = {sum}"); // 输出: 8
    }
    
    // 4. 从代码字符串中调用方法
    string scriptCode = @"
        function multiply(a, b) {
            return a * b;
        }
        
        module.exports = { multiply };
    ";
    
    var multiplyResult = await jintRunner.CallMethodFromScriptAsync(scriptCode, "multiply", 7, 8);
    if (multiplyResult.Success)
    {
        int product = jintRunner.GetResult<int>(multiplyResult);
        Console.WriteLine($"7 * 8 = {product}"); // 输出: 56
    }
    
    // 5. 传递复杂对象参数
    var user = new {
        firstName = "John",
        lastName = "Doe",
        email = "john@example.com",
        age = 25
    };
    
    var userResult = await jintRunner.CallMethodAsync("./test_script.js", "processUser", user);
    if (userResult.Success)
    {
        dynamic processedUser = jintRunner.GetResult<dynamic>(userResult);
        Console.WriteLine($"全名: {processedUser.fullName}"); // 输出: John Doe
        Console.WriteLine($"邮箱: {processedUser.email}");
        Console.WriteLine($"是否成年: {processedUser.isAdult}"); // 输出: true
    }
    
    // 6. 处理数组和集合
    var numbers = new int[] { 1, 2, 3, 4, 5 };
    var sumResult = await jintRunner.CallMethodFromScriptAsync(@"
        function sumArray(arr) {
            return arr.reduce((a, b) => a + b, 0);
        }
        module.exports = { sumArray };
    ", "sumArray", numbers);
    
    if (sumResult.Success)
    {
        int total = jintRunner.GetResult<int>(sumResult);
        Console.WriteLine($"数组总和: {total}"); // 输出: 15
    }
    
    // 7. 同步方法调用（适用于简单场景）
    var syncResult = jintRunner.ExecuteScript("console.log('同步执行'); 1 + 1;");
    Console.WriteLine($"同步执行结果: {syncResult.Output}");
    
    // 8. 直接执行并获取结果值（Evaluate）
    var evalResult = jintRunner.Evaluate("2 + 3 * 4");
    Console.WriteLine($"计算结果: {evalResult.AsNumber()}"); // 输出: 14
    
    // 9. 设置和获取变量
    jintRunner.SetValue("userName", "John");
    jintRunner.SetValue("userAge", 25);
    var name = jintRunner.GetValue("userName");
    var age = jintRunner.GetValue("userAge");
    Console.WriteLine($"用户名: {name.AsString()}, 年龄: {age.AsNumber()}");
    
    // 10. 直接调用函数（Invoke）
    jintRunner.Evaluate(@"
        function multiply(a, b) {
            return a * b;
        }
    ");
    var multiplyResult = jintRunner.Invoke("multiply", 5, 6);
    Console.WriteLine($"5 * 6 = {multiplyResult.AsNumber()}"); // 输出: 30
    
    // 11. 获取所有函数和变量
    var functions = jintRunner.GetFunctions();
    var variables = jintRunner.GetVariables();
    Console.WriteLine($"函数数量: {functions.Count}, 变量数量: {variables.Count}");
    
    // 12. 控制台输出管理
    jintRunner.Evaluate("console.log('普通输出'); console.warn('警告'); console.error('错误');");
    Console.WriteLine($"控制台输出: {jintRunner.ConsoleOutput}");
    Console.WriteLine($"错误输出: {jintRunner.ConsoleError}");
    
    // 13. 错误处理
    var errorResult = await jintRunner.ExecuteScriptAsync("throw new Error('测试错误');");
    if (!errorResult.Success)
    {
        Console.WriteLine($"执行失败: {errorResult.Error}");
    }
}
```

#### 方式二：使用 NodeJsRunner（需要安装 Node.js）

```csharp
using WodToolKit.Script;

// 创建 Node.js 执行器（需要系统已安装 Node.js）
using (var nodeRunner = new NodeJsRunner())
{
    // 检查 Node.js 是否可用
    if (!nodeRunner.IsNodeAvailable())
    {
        Console.WriteLine("Node.js 未安装或不可用");
        return;
    }
    
    // 1. 基本的JavaScript代码执行
    var result = await nodeRunner.ExecuteScriptAsync(@"
        function test() {
            console.log('Hello from Node.js!');
            return 42;
        }
        
        test();");
    
    Console.WriteLine($"成功: {result.Success}");
    Console.WriteLine($"输出: {result.Output}");
    
    // 2. 调用 JavaScript 文件中的方法
    var addResult = await nodeRunner.CallMethodAsync("./test_script.js", "add", 5, 3);
    if (addResult.Success)
    {
        int sum = nodeRunner.GetResult<int>(addResult);
        Console.WriteLine($"5 + 3 = {sum}");
    }
    
    // 3. 调用异步函数（Node.js 支持完整的 async/await）
    var asyncResult = await nodeRunner.CallMethodAsync("./test_script.js", "fetchData", 123);
    if (asyncResult.Success)
    {
        dynamic data = nodeRunner.GetResult<dynamic>(asyncResult);
        Console.WriteLine($"ID: {data.id}");
        Console.WriteLine($"名称: {data.name}");
    }
}
```

#### JavaScript 文件示例（test_script.js）

```javascript
// 简单的加法函数
function add(a, b) {
    return a + b;
}

// 对象处理函数
function processUser(user) {
    return {
        fullName: `${user.firstName} ${user.lastName}`,
        email: user.email,
        isAdult: user.age >= 18
    };
}

// 数组处理函数
function sumArray(arr) {
    return arr.reduce((a, b) => a + b, 0);
}

// 字符串处理函数
function formatMessage(name, age) {
    return `姓名: ${name}, 年龄: ${age}`;
}

// 异步函数（Node.js 支持）
async function fetchData(id) {
    await new Promise(resolve => setTimeout(resolve, 300));
    return {
        id: id,
        name: `Item ${id}`,
        status: 'active'
    };
}

// 导出函数（CommonJS 格式）
module.exports = {
    add,
    processUser,
    sumArray,
    formatMessage,
    fetchData
};
```

#### 使用建议

- **推荐使用 JintRunner**：无需安装 Node.js，性能更好，集成更方便，功能更丰富（支持 Evaluate、Invoke、SetValue、GetValue 等高级功能）
- **使用 NodeJsRunner**：当需要完整的 Node.js 生态系统支持时（如 npm 包、Node.js API 等）
- **两种执行器核心 API 完全兼容**：可以轻松切换，无需修改调用代码
- **JintRunner 额外功能**：提供变量管理、直接函数调用、控制台输出管理等高级功能，这些功能在 NodeJsRunner 中不可用

### 身份证验证示例

```csharp
using WodToolKit.src.Common;

// 1. 验证身份证号码是否合法
string idCard = "110101199001011234";
bool isValid = IDCard.IsIdCard(idCard);
Console.WriteLine($"身份证是否合法: {isValid}"); // 输出: true/false

// 2. 获取身份证对应的地址信息（省、市、区/县）
List<string> addressList = IDCard.GetCardAddress(idCard);
if (addressList.Count >= 2)
{
    Console.WriteLine($"省份: {addressList[0]}");
    Console.WriteLine($"城市: {addressList[1]}");
    if (addressList.Count >= 3)
    {
        Console.WriteLine($"区县: {addressList[2]}");
    }
}
else if (addressList.Count == 1)
{
    Console.WriteLine($"省份: {addressList[0]}");
}

// 3. 获取身份证对应的性别
string gender = IDCard.GetGender(idCard);
Console.WriteLine($"性别: {gender}"); // 输出: "男" 或 "女"

// 4. 完整示例：验证并提取身份证信息
string testIdCard = "110101199001011234";
if (IDCard.IsIdCard(testIdCard))
{
    Console.WriteLine("身份证验证通过");
    
    var address = IDCard.GetCardAddress(testIdCard);
    Console.WriteLine($"地址: {string.Join(" ", address)}");
    
    string genderInfo = IDCard.GetGender(testIdCard);
    Console.WriteLine($"性别: {genderInfo}");
}
else
{
    Console.WriteLine("身份证号码不合法");
}
```

### OCR 识别示例

```csharp
using WodToolKit.Ocr.UmiOcr;
using System.Collections.Generic;

// 1. 创建图片 OCR 实例（默认连接本地服务 http://127.0.0.1:1224）
var ocr = new OCR();

// 2. 基本图片 OCR 识别（使用默认参数）
string imgResult = ocr.Ocr("image.jpg");
Console.WriteLine($"识别结果: {imgResult}");

// 3. 指定识别语言和输出格式
string imgResult2 = ocr.Ocr("image.jpg", language: "简体中文", format: "json");
Console.WriteLine($"JSON 格式结果: {imgResult2}");

// 4. 启用角度检测
string imgResult3 = ocr.Ocr("image.jpg", angle: true);

// 5. 指定忽略区域（忽略图片中的某些区域）
var ignoreAreas = new List<int[][]>
{
    new int[][] { new int[] { 10, 20 }, new int[] { 100, 200 } },  // 第一个忽略区域
    new int[][] { new int[] { 150, 250 }, new int[] { 300, 400 } }  // 第二个忽略区域
};
string imgResult4 = ocr.Ocr("image.jpg", ignoreArea: ignoreAreas);

// 6. 文档 OCR（PDF 等）：仅需传入文件路径
var doc = new Doc();
var docResult = doc.Recognize("document.pdf");

// 想要保存结果文件路径：
Console.WriteLine(docResult.SavedFilePath);

// 想要识别文本内容：
Console.WriteLine(docResult.TextContent);

// 7. 异步用法（推荐）：同步方法均提供 Async 版本
// string imgResultAsync = await ocr.OcrAsync("image.jpg");
// var docResultAsync = await doc.RecognizeAsync("document.pdf");
```

### Base64 编码示例

```csharp
using WodToolKit.src.Common;

// 1. 从文件路径编码为 Base64
string base64FromFile = Common.Base64Encode(@"C:\path\to\image.jpg");

// 2. 从字节数组编码为 Base64
byte[] fileBytes = File.ReadAllBytes("image.jpg");
string base64FromBytes = Common.Base64Encode(fileBytes);

// 3. 从字符串编码为 Base64（使用 UTF-8 编码）
string base64FromText = Common.Base64Encode("Hello World", null);
// 或明确指定编码
string base64FromText2 = Common.Base64Encode("你好世界", Encoding.UTF8);
```

### 通用工具方法示例

```csharp
using WodToolKit.src.Common;

// 1. 生成随机 16 进制字符串（线程安全）
string hex = Common.Generate(32, true);
Console.WriteLine($"随机Hex: {hex}");

// 2. 获取指定年份的生肖
string zodiac = Common.getChineseZodiac(2024);
Console.WriteLine($"2024年生肖: {zodiac}");

// 3. 获取文件扩展名
string ext = Common.GetFileExtension("document.pdf");
Console.WriteLine($"扩展名: {ext}"); // 输出: pdf

// 4. 生成随机字符串（首位为字母）
string randomStr = Common.GetRandomString(10);
Console.WriteLine($"随机字符串: {randomStr}");
```

### 临时请求头示例

```csharp
using WodToolKit.Http;

// 设置临时请求头（仅对下一次请求有效）
var request = new HttpRequestClass();
request.SetTemporaryHeader("X-Custom-Header", "custom-value")
       .SetTemporaryHeader("Authorization", "Bearer token")
       .Open("https://api.example.com/data", HttpMethod.Get)
       .Send();
// 请求发送后，临时头会自动清除
var response = request.GetResponse();
```

## 项目架构与组织

WodToolKit采用模块化设计，各功能模块相互独立，便于扩展和维护。整体架构围绕核心功能模块展开，通过清晰的命名空间和类层次结构提供统一的使用体验。

### 核心模块关系

```
WodToolKit
├── Http/          # HTTP请求与Cookie管理
│   ├── HttpRequestClass  # HTTP客户端实现
│   └── CookieManager     # Cookie管理
├── WebSocket/     # WebSocket客户端
│   └── WebSocketClient   # 手写 RFC6455 客户端（支持代理/自定义头/分片）
├── Json/          # JSON处理
│   └── EasyJson          # 简化的JSON序列化与反序列化
├── Cache/         # 缓存功能
│   └── TempCache         # 内存缓存实现
├── Thread/        # 线程管理
│   └── SimpleThreadPool  # 线程池实现
├── Encode/        # 加密功能
│   └── AesCrypt          # AES加密解密
├── Script/        # 脚本执行
│   ├── JintRunner        # Jint JavaScript执行器（纯.NET）
│   └── NodeJsRunner      # Node.js脚本执行器
├── UmiOCR/        # OCR 识别（可选集成，需外部 Umi-OCR 服务）
│   ├── OCR               # 图片 OCR（/api/ocr）
│   └── Doc               # 文档 OCR（/api/doc）
└── Common/        # 通用工具
    ├── IDCard            # 身份证验证与信息提取
    └── Common            # 通用工具方法（Base64编码等）
```

### 项目结构

```
├── src/
│   ├── Cache/          # 缓存相关功能
│   ├── Common/         # 通用工具功能（身份证验证等）
│   ├── Encode/         # 加密相关功能
│   ├── Http/           # HTTP相关功能
│   ├── WebSocket/      # WebSocket客户端功能
│   ├── Json/           # JSON处理功能
│   ├── Script/         # JavaScript执行和方法调用功能
│   ├── Thread/         # 线程管理功能
│   └── UmiOCR/         # OCR 识别功能
├── WodToolKit.csproj   # 项目文件
└── README.md           # 项目文档
```

## 依赖项

- System.Text.Json - JSON处理
- Microsoft.CSharp - 动态类型支持
- System.Security.Cryptography - 加密功能支持

## 许可证

本项目采用MIT许可证。详情请参阅[LICENSE](LICENSE)文件。

## 问题反馈与贡献

### 问题反馈

我们非常重视您的使用体验，如果您在使用过程中遇到任何问题或有任何建议，请通过以下方式反馈：

1. **GitHub Issues**：在项目仓库中创建新的Issue，详细描述您遇到的问题或提出的功能建议
   - 请尽可能提供详细的复现步骤
   - 如遇错误，请提供完整的错误信息和堆栈跟踪
   - 说明您使用的WodToolKit版本和环境信息

2. **代码贡献**

   我们非常欢迎社区贡献！如果您想要为项目贡献代码，请遵循以下步骤：

   1. **Fork 项目仓库**
      - 在GitHub上点击"Fork"按钮创建您自己的仓库副本

   2. **克隆仓库**
      ```bash
      git clone https://github.com/thiswod/WodToolKit.git
      cd WodToolKit
      ```

   3. **创建分支**
      ```bash
      git checkout -b feature/您的功能名称
      ```

   4. **实现功能或修复问题**
      - 请确保您的代码风格与项目保持一致
      - 为新功能添加适当的测试用例
      - 更新相关文档

   5. **提交更改**
      ```bash
      git commit -m "描述您的更改"
      ```

   6. **推送到您的Fork**
      ```bash
      git push origin feature/您的功能名称
      ```

   7. **创建Pull Request**
      - 在GitHub上导航到原始仓库
      - 点击"New Pull Request"按钮
      - 选择您的分支并提交PR
      - 请在PR描述中详细说明您的更改内容和目的

### 开发规范

为了保持代码质量和一致性，请遵循以下开发规范：

1. 代码风格：遵循C#标准代码约定
2. 注释：为公共方法和类添加适当的XML文档注释
3. 测试：新功能应包含单元测试
4. 兼容性：确保代码与.NET Standard 2.1兼容

## 作者

Wod