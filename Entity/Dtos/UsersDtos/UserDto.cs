using Entity.Models.IdentityModels;
using System;
using System.Linq.Expressions;

namespace Entity.Dtos.UsersDtos
{
    /// <summary>
    /// 用户查询结果。
    /// </summary>
    /// <remarks>
    /// <para>接口不能直接返回 <c>ApplicationUser</c>:它继承自 <c>IdentityUser</c>,序列化后会把
    /// <c>PasswordHash</c>、<c>SecurityStamp</c>、<c>ConcurrencyStamp</c>、<c>NormalizedUserName</c>、
    /// <c>NormalizedEmail</c> 以及四个导航集合一起吐给客户端。</para>
    /// <para>所有对外的用户接口一律返回这个 DTO。往里加字段时留意:列出来的字段会随接口返回。</para>
    /// </remarks>
    public class UserDto
    {
        /// <summary>
        /// 用户 Id
        /// </summary>
        public string Id { get; set; }

        /// <summary>
        /// 用户名
        /// </summary>
        public string UserName { get; set; }

        /// <summary>
        /// 邮箱
        /// </summary>
        public string Email { get; set; }

        /// <summary>
        /// 手机号
        /// </summary>
        public string PhoneNumber { get; set; }

        /// <summary>
        /// 邮箱是否已确认
        /// </summary>
        public bool EmailConfirmed { get; set; }

        /// <summary>
        /// 手机号是否已确认
        /// </summary>
        public bool PhoneNumberConfirmed { get; set; }

        /// <summary>
        /// 是否启用双因素认证
        /// </summary>
        public bool TwoFactorEnabled { get; set; }

        /// <summary>
        /// 是否允许锁定
        /// </summary>
        public bool LockoutEnabled { get; set; }

        /// <summary>
        /// 锁定截止时间,null 表示未锁定
        /// </summary>
        public DateTimeOffset? LockoutEnd { get; set; }

        /// <summary>
        /// 连续登录失败次数
        /// </summary>
        public int AccessFailedCount { get; set; }

        /// <summary>
        /// 查询投影:在数据库侧就只取需要的列,敏感列不会进内存。
        /// 用法:<c>_userManager.Users.Select(UserDto.Projection)</c>
        /// </summary>
        public static Expression<Func<ApplicationUser, UserDto>> Projection => u => new UserDto
        {
            Id = u.Id,
            UserName = u.UserName,
            Email = u.Email,
            PhoneNumber = u.PhoneNumber,
            EmailConfirmed = u.EmailConfirmed,
            PhoneNumberConfirmed = u.PhoneNumberConfirmed,
            TwoFactorEnabled = u.TwoFactorEnabled,
            LockoutEnabled = u.LockoutEnabled,
            LockoutEnd = u.LockoutEnd,
            AccessFailedCount = u.AccessFailedCount
        };

        /// <summary>
        /// 内存映射:用于已经拿到实体的情况(FindByIdAsync / FindByNameAsync)。
        /// </summary>
        /// <remarks>字段必须与 <see cref="Projection"/> 保持一致,改一处要同步另一处。</remarks>
        /// <param name="user">用户实体</param>
        /// <returns>用户 DTO</returns>
        public static UserDto FromEntity(ApplicationUser user)
        {
            if (user == null)
            {
                return null;
            }
            return new UserDto
            {
                Id = user.Id,
                UserName = user.UserName,
                Email = user.Email,
                PhoneNumber = user.PhoneNumber,
                EmailConfirmed = user.EmailConfirmed,
                PhoneNumberConfirmed = user.PhoneNumberConfirmed,
                TwoFactorEnabled = user.TwoFactorEnabled,
                LockoutEnabled = user.LockoutEnabled,
                LockoutEnd = user.LockoutEnd,
                AccessFailedCount = user.AccessFailedCount
            };
        }
    }

    /// <summary>
    /// <see cref="ApplicationUser"/> 到 <see cref="UserDto"/> 的映射扩展
    /// </summary>
    public static class ApplicationUserExtensions
    {
        /// <summary>
        /// 转成对外可返回的 DTO,屏蔽密码哈希等敏感字段
        /// </summary>
        /// <param name="user">用户实体</param>
        /// <returns>用户 DTO,实体为 null 时返回 null</returns>
        public static UserDto ToDto(this ApplicationUser user)
        {
            return UserDto.FromEntity(user);
        }
    }
}
