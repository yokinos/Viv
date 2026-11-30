using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Viv.Elysia.Request;
using Viv.Entity.Enums;

namespace Viv.Apex.Core.Entity.Dto.Menu
{
    /// <summary>新增/更新菜单。Id 为 0 是新增，否则按 Id 更新</summary>
    public class SaveMenuRequest : VivApiRequest
    {
        /// <summary>菜单Id，0 = 新增</summary>
        public long Id { get; set; }

        /// <summary>父节点Id，0 = 顶级</summary>
        public long ParentId { get; set; }

        /// <summary>菜单名称。</summary>
        [Required]
        [StringLength(100)]
        [DisplayName("菜单名称")]
        public string Title { get; set; } = string.Empty;

        /// <summary>目录 / 页面</summary>
        public EmMenuType Type { get; set; }

        /// <summary>
        /// 菜单编码（如 <c>user</c>），服务端页面级权限按它判定。同一应用内唯一、不带冒号；
        /// 冒号留给动作编码（<c>user:add</c>）。留空 = 源码里引用不到这个菜单。
        /// </summary>
        [StringLength(128)]
        [DisplayName("菜单编码")]
        public string? MenuCode { get; set; }

        /// <summary>图标标识</summary>
        [StringLength(500)]
        [DisplayName("图标")]
        public string? Icon { get; set; }

        /// <summary>排序号，越小越靠前</summary>
        public int Sort { get; set; }

        /// <summary>是否在菜单里展示</summary>
        public bool IsVisible { get; set; } = true;

        /// <summary>路由配置 JSON，由适配器按客户端技术栈解释；空表示这个节点没有路由</summary>
        public string? RouteConfig { get; set; }

        /// <summary>备注（仅后台使用）</summary>
        [StringLength(500)]
        [DisplayName("备注")]
        public string? Description { get; set; }

        /// <summary>启用 / 禁用</summary>
        public EmStatus Status { get; set; }

        public override string Validate()
        {
            if (string.IsNullOrWhiteSpace(Title))
                return "菜单名称不能为空";
            if (MenuCode?.Contains(':') == true)
                return "菜单编码不能包含冒号";
            if (ParentId < 0 || (Id > 0 && ParentId == Id))
                return ParentId < 0 ? "父菜单不合法" : "不能把自己设为父菜单";
            if (!Enum.IsDefined(Type) || !Enum.IsDefined(Status))
                return "菜单类型或状态不正确";
            return base.Validate();
        }
    }
}
