using Viv.Elysia.Request;

namespace Viv.Apex.Core.Entity.Dto.App
{
    /// <summary>删除指定应用下的一个菜单动作（权限点）。</summary>
    public class DeleteAppMenuActionRequest : VivApiRequest
    {
        /// <summary>动作所属的客户端应用 Id</summary>
        public long ClientAppId { get; set; }

        /// <summary>要删除的动作 Id</summary>
        public long Id { get; set; }

        public override string Validate()
        {
            if (ClientAppId <= 0)
                return "请指定应用";
            if (Id <= 0)
                return "请指定动作";
            return base.Validate();
        }
    }
}
