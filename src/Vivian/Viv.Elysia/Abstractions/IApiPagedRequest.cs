using System;
using System.Collections.Generic;
using System.Text;

namespace Viv.Elysia.Abstractions
{
    /// <summary>
    /// 分页请求
    /// </summary>
    public interface IApiPagedRequest
    {
        /// <summary>
        /// 分页请求页码
        /// </summary>
        public int PageIndex { get; set; }

        /// <summary>
        /// 分页请求每页数量
        /// </summary>
        public int PageSize { get; set; }

        /// <summary>
        /// 获取分页查询的SQL语句
        /// </summary>
        /// <returns></returns>
        (string sql, object parameters) GetSqlQuery();
    }
}
