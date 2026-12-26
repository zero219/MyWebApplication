using Entity.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.IdentityModel.Tokens;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Linq.Dynamic.Core.Tokenizer;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Common.Jwt
{
    public static class JwtHelper
    {
        /// <summary>
        /// 生成accessToken
        /// </summary>
        /// <param name="options">JWT 配置,含密钥、颁发者、接收者与有效期</param>
        /// <param name="claimList">业务声明</param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException">配置为空时抛出</exception>
        public static string GenerateAccessToken(JwtTokenOptions options, List<Claim> claimList)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }
            if (string.IsNullOrEmpty(options.Issuer) || string.IsNullOrEmpty(options.Audience) || string.IsNullOrEmpty(options.Secret))
            {
                throw new ArgumentException("JWT 配置不完整:Issuer、Audience、Secret 都不能为空", nameof(options));
            }
            var time = DateTime.Now;
            var nowTime = new DateTimeOffset(time).ToUnixTimeSeconds();
            // 过期时间由配置决定,不再硬编码 7 天 —— AccessToken 无法主动作废,有效期必须短
            var expiraTime = new DateTimeOffset(time.AddMinutes(options.AccessTokenLifetimeMinutes)).ToUnixTimeSeconds();
            var newclaimList = new List<Claim>
            {
                //sub (subject)：主题
                new Claim(JwtRegisteredClaimNames.Sub,"Jwt验证"),
                //jti (JWT ID)：编号,jwt的唯一身份标识，主要用来作为一次性token,从而回避重放攻击
                new Claim(JwtRegisteredClaimNames.Jti,Guid.NewGuid().ToString()),
                //iat (Issued At)：jwt的签发时间
                new Claim(JwtRegisteredClaimNames.Iat,$"{nowTime}"),
                //nbf (Not Before)：生效时间
                new Claim(JwtRegisteredClaimNames.Nbf,$"{nowTime}") ,
                //exp (expiration time)：过期时间，这个过期时间必须要大于签发时间
                new Claim (JwtRegisteredClaimNames.Exp,$"{expiraTime}"),
                //iss (issuer)：签发人
                new Claim(JwtRegisteredClaimNames.Iss,options.Issuer),
                //aud (audience)：受众,接收jwt的一方
                new Claim(JwtRegisteredClaimNames.Aud,options.Audience),
            };
            // 不为空就添加
            if (claimList != null && claimList.Count > 0)
            {
                newclaimList.AddRange(claimList);
            }
            // 加密算法
            var sig = SecurityAlgorithms.HmacSha256;
            //秘钥
            var key = options.GetSigningKey();
            //身份验证
            var creds = new SigningCredentials(key, sig);
            //创建jwtToken
            var jwtToken = new JwtSecurityToken(claims: newclaimList, signingCredentials: creds);
            //token转token字符串
            var tokenStr = new JwtSecurityTokenHandler().WriteToken(jwtToken);

            return tokenStr;
        }

        /// <summary>
        ///  生成refreshToken
        /// </summary>
        /// <returns></returns>
        public static string GenerateRefreshToken()
        {
            var randomNumber = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(randomNumber);
                return Convert.ToBase64String(randomNumber);
            }
        }

        /// <summary>
        /// 验证accessToken(允许已过期,用于刷新令牌流程)
        /// </summary>
        /// <param name="token">accessToken</param>
        /// <param name="options">JWT 配置</param>
        /// <returns>校验通过返回声明主体,否则返回 null</returns>
        public static ClaimsPrincipal GetPrincipalFromExpiredToken(string token, JwtTokenOptions options)
        {
            if (string.IsNullOrEmpty(token) || options == null)
            {
                return null;
            }
            try
            {
                var tokenHandler = new JwtSecurityTokenHandler();
                var principal = tokenHandler.ValidateToken(token, new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = options.GetSigningKey(),
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidIssuer = options.Issuer,
                    ValidAudience = options.Audience,
                    ValidateLifetime = false // 允许过期的 Token
                }, out var securityToken);

                if (!(securityToken is JwtSecurityToken jwtSecurityToken) ||
                    !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase))
                {
                    return null;
                }
                return principal;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 校验accessToken是否过期
        /// </summary>
        /// <param name="token">accessToken</param>
        /// <param name="options">JWT 配置</param>
        /// <returns>校验通过返回声明主体,否则返回 null</returns>
        public static ClaimsPrincipal VerifyToken(string token, JwtTokenOptions options)
        {
            if (string.IsNullOrEmpty(token) || options == null)
            {
                return null;
            }
            try
            {
                //创建 JwtSecurityTokenHandler 实例, 该实例用于读取和验证 JWT
                var jwtHandler = new JwtSecurityTokenHandler();
                // 读取 JWT
                JwtSecurityToken jwtToken = jwtHandler.ReadJwtToken(token);
                // 检查是否可以读取 Token
                if (!jwtHandler.CanReadToken(token))
                {
                    return null;
                }
                // 创建一个 TokenValidationParameters 对象，配置了 JWT 的验证参数，包括发行者验证、受众验证、生存期验证、签名密钥验证等。
                var validationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = options.Issuer,
                    ValidAudience = options.Audience,
                    IssuerSigningKey = options.GetSigningKey()
                };
                // 验证令牌
                var principal = jwtHandler.ValidateToken(token, validationParameters, out SecurityToken validatedToken);
                // 检查用户是否已认证
                if (!principal.Identity.IsAuthenticated)
                {
                    return null;
                }
                return principal;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
