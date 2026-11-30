using Dapper;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.App
{
    /// <summary>挂着这个应用的文章。Id 用逗号包裹后再匹配，避免 1 命中 11。</summary>
    public class AppArticlePageRequest : VivApiPagedRequest
    {
        public AppArticlePageRequest()
        {
            PageIndex = 1;
            PageSize = 20;
        }

        public long ClientAppId { get; set; }

        [StringLength(100)]
        [DisplayName("关键字")]
        public string? Keyword { get; set; }

        public override (string sql, object parameters) GetSqlQuery()
        {
            var parameters = new DynamicParameters();
            parameters.Add("@ClientAppId", ClientAppId.ToString());
            var sql = new StringBuilder("""
                SELECT Id, ClientAppIds, Title, Content, Remark, Status
                FROM AtClientAppArticle
                WHERE IsDeleted = 0
                  AND (',' + REPLACE(ISNULL(ClientAppIds, ''), ' ', '') + ',') LIKE '%,' + @ClientAppId + ',%'
                """);
            if (!Keyword.IsNullOrEmpty())
            {
                sql.Append(" AND Title LIKE @Keyword");
                parameters.Add("@Keyword", $"%{Keyword.Trim()}%");
            }

            sql.Append(" ORDER BY Id DESC");
            return (sql.ToString(), parameters);
        }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            return base.Validate();
        }
    }
}
