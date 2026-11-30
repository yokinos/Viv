using Dapper;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.User
{
    /// <summary>平台角色分页。关键字匹配名称或编码。</summary>
    public class RolePageRequest : VivApiPagedRequest
    {
        public RolePageRequest()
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
                SELECT Id, Name, RoleCode, Remark, Status
                FROM AtUserRole
                WHERE IsDeleted = 0 AND UserType = @UserType
                """);

            if (!Keyword.IsNullOrEmpty())
            {
                sql.Append(" AND (Name LIKE @Keyword OR RoleCode LIKE @Keyword)");
                parameters.Add("@Keyword", $"%{Keyword.Trim()}%");
            }

            sql.Append(" ORDER BY Id ASC");
            return (sql.ToString(), parameters);
        }
    }
}
