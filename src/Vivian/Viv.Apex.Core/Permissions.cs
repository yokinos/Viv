using System;
using System.Collections.Generic;
using System.Text;
using Viv.Elysia.Attributes;

namespace Viv.Apex.Core
{
    /// <summary>
    /// 权限编码常量。两套编码靠<b>冒号</b>区分，判定入口见 <c>[VivRequirePermission]</c>：
    ///
    /// <list type="bullet">
    /// <item><description>不带冒号（<c>app</c> / <c>user</c>）= 页面 / 模块权限，对应 <c>AtMenu.MenuCode</c>；</description></item>
    /// <item><description>带冒号（<c>app:add</c>）= 操作权限，对应 <c>AtMenuAction.ActionCode</c>。</description></item>
    /// </list>
    ///
    /// <para><b>编码是唯一标识</b>：写错不会编译报错，只会在运行期表现成「没权限」，
    /// 所以一律用常量、不写裸字符串。新增编码必须同时在 <c>apex-seed.sql</c> 里种下同一串字符，
    /// 否则解不到位号 —— 只有超管能进。</para>
    ///
    /// <para><b>这里的结构就是后台的选码树</b>：<see cref="Viv.Elysia.Permission.PermissionCatalog"/>
    /// 反射本类，<c>[PermissionLabel]</c> 决定展示名，嵌套类变分组、常量变叶子。
    /// 新增编码时把中文名一起标上，前端下拉才看得懂。</para>
    /// </summary>
    public class Permissions
    {
        /// <summary>应用管理：应用本身，以及挂在其下的菜单、版本、配置、公告、轮播、文章。</summary>
        [PermissionLabel("应用")]
        public class App
        {
            /// <summary>App 模块（目录 <c>app</c>）——能进应用管理即成立，读接口用它。</summary>
            [PermissionLabel("应用管理")]
            public const string Menu = "app";

            [PermissionLabel("新增应用")]
            public const string Add = "app:add";

            [PermissionLabel("编辑应用")]
            public const string Edit = "app:edit";

            [PermissionLabel("删除应用")]
            public const string Delete = "app:delete";

            /// <summary>菜单结构维护：菜单、子页面、动作（权限点）的增删改。</summary>
            [PermissionLabel("菜单结构维护")]
            public const string MenuManage = "app:menu";

            /// <summary>应用安装包版本维护。</summary>
            [PermissionLabel("应用版本")]
            public const string Version = "app:version";

            /// <summary>应用配置维护。</summary>
            [PermissionLabel("应用配置")]
            public const string Setting = "app:setting";

            /// <summary>应用公告维护。</summary>
            [PermissionLabel("公告管理")]
            public const string Notice = "app:notice";

            /// <summary>应用轮播维护。</summary>
            [PermissionLabel("轮播管理")]
            public const string Carousel = "app:carousel";

            /// <summary>应用文章维护。</summary>
            [PermissionLabel("文章管理")]
            public const string Article = "app:article";
        }

        /// <summary>系统设置 → 员工管理：员工、角色与角色授权。</summary>
        [PermissionLabel("员工与角色")]
        public class User
        {
            /// <summary>员工管理页面（<c>user</c>）——读接口用它。</summary>
            [PermissionLabel("员工管理")]
            public const string Menu = "user";

            [PermissionLabel("新增员工")]
            public const string Add = "user:add";

            [PermissionLabel("编辑员工")]
            public const string Edit = "user:edit";

            /// <summary>角色与授权：角色的增改、员工挂角色、角色绑应用和权限位。</summary>
            [PermissionLabel("角色与授权")]
            public const string Role = "user:role";
        }

        /// <summary>系统设置 → 组织管理。</summary>
        [PermissionLabel("组织")]
        public class Org
        {
            /// <summary>组织管理页面（<c>org</c>）——读接口用它。</summary>
            [PermissionLabel("组织管理")]
            public const string Menu = "org";

            [PermissionLabel("新增组织")]
            public const string Add = "org:add";

            [PermissionLabel("编辑组织")]
            public const string Edit = "org:edit";

            [PermissionLabel("删除组织")]
            public const string Delete = "org:delete";

            /// <summary>应用上限与点数调整。动的是钱，单独一个编码。</summary>
            [PermissionLabel("应用上限与点数")]
            public const string Ceiling = "org:ceiling";

            /// <summary>可售版本范围调整。</summary>
            [PermissionLabel("可售版本范围")]
            public const string SellRights = "org:sellRights";
        }

        /// <summary>系统设置 → 版本管理：平台售卖版本。</summary>
        [PermissionLabel("版本")]
        public class Version
        {
            /// <summary>版本管理页面（<c>version</c>）——读接口用它。</summary>
            [PermissionLabel("版本管理")]
            public const string Menu = "version";

            [PermissionLabel("新增版本")]
            public const string Add = "version:add";

            [PermissionLabel("编辑版本")]
            public const string Edit = "version:edit";
        }
    }
}
