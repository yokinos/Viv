using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.App
{
    /// <summary>某个应用下的安装包版本分页。关键字匹配展示版本号或数字版本号。</summary>
    public class AppVersionPageRequest : VivApiPagedRequest
    {
        public AppVersionPageRequest()
        {
            PageIndex = 1;
            PageSize = 20;
        }

        public long ClientAppId { get; set; }

        [StringLength(32)]
        [DisplayName("关键字")]
        public string? Keyword { get; set; }

        public override (string sql, object parameters) GetSqlQuery()
        {
            var parameters = new Dapper.DynamicParameters();
            parameters.Add("@ClientAppId", ClientAppId);

            var sql = new StringBuilder("""
                SELECT Id, ClientAppId, VersionCode, Version, UpdateRemark, DownloadUrl, UpdateType, Status
                FROM AtClientAppVersion
                WHERE IsDeleted = 0 AND ClientAppId = @ClientAppId
                """);

            if (!Keyword.IsNullOrEmpty())
            {
                sql.Append(" AND (Version LIKE @Keyword OR CAST(VersionCode AS varchar(16)) LIKE @Keyword)");
                parameters.Add("@Keyword", $"%{Keyword.Trim()}%");
            }

            sql.Append(" ORDER BY VersionCode DESC, Id DESC");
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
