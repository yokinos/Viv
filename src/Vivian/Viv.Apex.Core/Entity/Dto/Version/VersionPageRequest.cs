using Dapper;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.Version
{
    /// <summary>售卖版本分页。关键字匹配名称或编码。</summary>
    public class VersionPageRequest : VivApiPagedRequest
    {
        public VersionPageRequest()
        {
            PageIndex = 1;
            PageSize = 20;
        }

        [StringLength(100)]
        [DisplayName("关键字")]
        public string? Keyword { get; set; }

        public override (string sql, object parameters) GetSqlQuery()
        {
            var parameters = new DynamicParameters();
            var sql = new StringBuilder("""
                SELECT Id, Name, Code, Price, ValidDays, Description, Status, Remark
                FROM AtSystemVersion
                WHERE IsDeleted = 0
                """);

            if (!Keyword.IsNullOrEmpty())
            {
                sql.Append(" AND (Name LIKE @Keyword OR Code LIKE @Keyword)");
                parameters.Add("@Keyword", $"%{Keyword.Trim()}%");
            }

            sql.Append(" ORDER BY Id ASC");
            return (sql.ToString(), parameters);
        }
    }
}
