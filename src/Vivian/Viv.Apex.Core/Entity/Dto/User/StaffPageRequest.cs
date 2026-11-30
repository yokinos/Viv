using Dapper;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.User
{
    /// <summary>平台员工分页。只查运营平台账号，关键字匹配登录名、昵称或手机号。</summary>
    public class StaffPageRequest : VivApiPagedRequest
    {
        public StaffPageRequest()
        {
            PageIndex = 1;
            PageSize = 20;
        }

        /// <summary>关键字，可空。</summary>
        [StringLength(100)]
        [DisplayName("关键字")]
        public string? Keyword { get; set; }

        public override (string sql, object parameters) GetSqlQuery()
        {
            var parameters = new DynamicParameters();
            parameters.Add("@UserType", (byte)EmUserType.Master);

            var sql = new StringBuilder("""
                SELECT Id, Name, NickName, Phone, IsSuperAdmin, Status
                FROM AtUser
                WHERE IsDeleted = 0 AND UserType = @UserType
                """);

            if (!Keyword.IsNullOrEmpty())
            {
                sql.Append(" AND (Name LIKE @Keyword OR NickName LIKE @Keyword OR Phone LIKE @Keyword)");
                parameters.Add("@Keyword", $"%{Keyword.Trim()}%");
            }

            sql.Append(" ORDER BY Id ASC");
            return (sql.ToString(), parameters);
        }
    }
}
