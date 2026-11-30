using Dapper;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.App
{
    public class AppSettingPageRequest : VivApiPagedRequest
    {
        public AppSettingPageRequest()
        {
            PageIndex = 1;
            PageSize = 20;
        }

        public long ClientAppId { get; set; }

        [StringLength(128)]
        [DisplayName("关键字")]
        public string? Keyword { get; set; }

        public override (string sql, object parameters) GetSqlQuery()
        {
            var parameters = new DynamicParameters();
            parameters.Add("@ClientAppId", ClientAppId);
            var sql = new StringBuilder("""
                SELECT Id, ClientAppId, GroupId, ConfigKey, ConfigValue, Name, Remark, Status
                FROM AtClientAppSetting
                WHERE IsDeleted = 0 AND ClientAppId = @ClientAppId
                """);
            if (!Keyword.IsNullOrEmpty())
            {
                sql.Append(" AND (Name LIKE @Keyword OR ConfigKey LIKE @Keyword)");
                parameters.Add("@Keyword", $"%{Keyword.Trim()}%");
            }

            sql.Append(" ORDER BY ConfigKey ASC, Id ASC");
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
