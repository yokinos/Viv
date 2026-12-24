using Viv.Contracts.Abstractions.Models;

namespace Viv.Nana.Pulsar
{
    /// <summary>
    /// Pulsar 路由上下文 —— 发布方发消息时能拿到的业务信息。
    ///
    /// 刻意不叫 TenantId、也不限定 long：业务租户在 Viv 里体现为 <see cref="VivContextContent.SubjectId"/>
    /// （可能是 TenantId / OrgId / CompanyId）与 <see cref="VivContextContent.AppId"/>，
    /// 路由实现可以按任意口径映射，甚至可以忽略它们按事件类型分。
    /// </summary>
    public sealed record PulsarRouteContext(Type EventType, VivContextContent? Context)
    {
        public long AppId => Context?.AppId ?? 0;

        public long SubjectId => Context?.SubjectId ?? 0;
    }
}
