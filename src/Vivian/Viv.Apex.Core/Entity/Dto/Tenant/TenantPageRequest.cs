using Dapper;
using System.Text;
using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.Tenant
{
    /// <summary>租户分页。只列未删除的租户，按 Id 升序（批处理翻页要稳定顺序）。</summary>
    public class TenantPageRequest : VivApiPagedRequest
    {
        public TenantPageRequest()
        {
            PageIndex = 1;
            PageSize = 20;
        }

        public override (string sql, object parameters) GetSqlQuery()
        {
            var sql = new StringBuilder("""
                SELECT Id, OrgId, CompanyId, Name, Code, SystemVersionId, ExpireTime, IsTrialUse, PurchaseMode, Status, Remark
                FROM AtTenant
                WHERE IsDeleted = 0
                ORDER BY Id ASC
                """);

            return (sql.ToString(), new DynamicParameters());
        }
    }
}
