using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;

namespace Common.Middleware
{
    /// <summary>
    /// 全局异常处理中间件
    /// </summary>
    /// <remarks>
    /// 开发环境也走这里(不再用 DeveloperExceptionPage),响应格式统一;
    /// 开发时要看堆栈,看日志 —— 中间件会把完整异常写进日志。
    /// </remarks>
    public class ExceptionHandlingMiddleware : IMiddleware
    {
        private readonly ILogger<ExceptionHandlingMiddleware> _logger;

        /// <summary>
        /// 运行环境。用它判断是否返回堆栈,而不是自己读环境变量 ——
        /// 后者在直接 dotnet Api.dll 启动、没走 launchSettings.json 时会判断错误。
        /// </summary>
        private readonly IHostEnvironment _hostEnvironment;

        /// <summary>
        /// 序列化选项:允许中文直接输出,不做 \uXXXX 转义
        /// </summary>
        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public ExceptionHandlingMiddleware(ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment hostEnvironment)
        {
            _logger = logger;
            _hostEnvironment = hostEnvironment;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            try
            {
                // 调用下一个中间件或控制器
                await next(context);
            }
            catch (Exception ex)
            {
                // 记录完整异常(含堆栈)。原来只记 ex.Message,出问题时看不到调用链,无从定位
                _logger.LogError(ex, "全局异常:{Method} {Path}", context.Request.Method, context.Request.Path);

                // 响应头已经发出时不能再改状态码或写内容,
                // 强行写会抛 InvalidOperationException,把真正的异常盖掉
                if (context.Response.HasStarted)
                {
                    return;
                }

                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/json; charset=utf-8";

                // 只有开发环境才把堆栈返回给客户端,避免生产环境泄露内部实现细节
                var isDevelopment = string.Equals(
                    _hostEnvironment.EnvironmentName,
                    "Development",
                    StringComparison.OrdinalIgnoreCase);

                string json;
                if (isDevelopment)
                {
                    json = JsonSerializer.Serialize(new
                    {
                        success = false,
                        message = "发生错误，请稍后再试。",
                        detail = ex.ToString()
                    }, SerializerOptions);
                }
                else
                {
                    json = JsonSerializer.Serialize(new
                    {
                        success = false,
                        message = "发生错误，请稍后再试。"
                    }, SerializerOptions);
                }

                await context.Response.WriteAsync(json);
            }
        }
    }
}
