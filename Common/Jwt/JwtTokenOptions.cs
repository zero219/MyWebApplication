using Microsoft.IdentityModel.Tokens;
using System;
using System.Text;

namespace Common.Jwt
{
    /// <summary>
    /// JWT 配置,对应配置文件中的 <c>JwtTokenManagement</c> 节点。
    /// </summary>
    /// <remarks>
    /// <para>密钥<see cref="Secret"/>不要写进 appsettings.json —— 那个文件会进版本库。</para>
    /// <para>改用下面任一方式提供(按优先级从高到低会被配置链覆盖):</para>
    /// <list type="number">
    /// <item>环境变量:<c>JwtTokenManagement__Secret</c>(Linux 下用 <c>__</c> 分隔层级,生产环境用这个)</item>
    /// <item>开发环境用户机密:<c>dotnet user-secrets set "JwtTokenManagement:Secret" "&lt;值&gt;"</c></item>
    /// </list>
    /// </remarks>
    public class JwtTokenOptions
    {
        /// <summary>
        /// 配置节点名
        /// </summary>
        public const string SectionName = "JwtTokenManagement";

        /// <summary>
        /// 签名密钥。
        /// HMAC-SHA256 要求密钥至少 256 bit(32 字节),不足会在签发时抛 IDX10720。
        /// </summary>
        public string Secret { get; set; }

        /// <summary>
        /// 颁发者(iss)
        /// </summary>
        public string Issuer { get; set; }

        /// <summary>
        /// 接收者(aud)
        /// </summary>
        public string Audience { get; set; }

        /// <summary>
        /// AccessToken 有效期(分钟)。默认 30。
        /// </summary>
        /// <remarks>
        /// AccessToken 是无状态的,签发后无法作废,只能等它过期,所以要短;
        /// 需要更长的登录态由 RefreshToken 承担。
        /// </remarks>
        public int AccessTokenLifetimeMinutes { get; set; } = 30;

        /// <summary>
        /// RefreshToken 有效期(天)。默认 7。
        /// </summary>
        /// <remarks>
        /// RefreshToken 存在服务端(库里),可随时作废,所以可以比 AccessToken 长得多。
        /// </remarks>
        public int RefreshTokenLifetimeDays { get; set; } = 7;

        /// <summary>
        /// 取得签名密钥。签发与验证都必须走这个方法,避免两边编码方式不一致导致验签失败。
        /// </summary>
        public SymmetricSecurityKey GetSigningKey()
        {
            return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret));
        }

        /// <summary>
        /// 启动期校验。配置缺失或密钥过短时直接让应用启动失败,
        /// 而不是等到用户调登录接口时才抛一个看不懂的异常。
        /// </summary>
        /// <exception cref="InvalidOperationException">配置不合法时抛出</exception>
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Secret))
            {
                throw new InvalidOperationException(
                    $"未配置 JWT 签名密钥。请设置环境变量 {SectionName}__Secret," +
                    $"或在开发环境执行:dotnet user-secrets set \"{SectionName}:Secret\" \"<至少32字节的随机串>\"");
            }

            var keyBytes = Encoding.UTF8.GetByteCount(Secret);
            if (keyBytes < 32)
            {
                throw new InvalidOperationException(
                    $"JWT 签名密钥长度不足:当前 {keyBytes} 字节,HMAC-SHA256 要求至少 32 字节(256 bit)。");
            }

            if (string.IsNullOrWhiteSpace(Issuer))
            {
                throw new InvalidOperationException($"未配置 JWT 颁发者:{SectionName}:Issuer");
            }

            if (string.IsNullOrWhiteSpace(Audience))
            {
                throw new InvalidOperationException($"未配置 JWT 接收者:{SectionName}:Audience");
            }

            if (AccessTokenLifetimeMinutes <= 0)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:AccessTokenLifetimeMinutes 必须大于 0,当前为 {AccessTokenLifetimeMinutes}");
            }

            if (RefreshTokenLifetimeDays <= 0)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:RefreshTokenLifetimeDays 必须大于 0,当前为 {RefreshTokenLifetimeDays}");
            }
        }
    }
}
