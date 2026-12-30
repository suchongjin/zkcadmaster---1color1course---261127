using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WarpKnittingCAD.Model.Common
{
    /// <summary>
    /// 数据表格分页
    /// </summary>
    public class Pagination
    {
        #region 默认方案

        /// <summary>
        /// 当前页码
        /// </summary>
        public int PageIndex { get; set; } = 1;

        /// <summary>
        /// 每页行数
        /// </summary>
        public int PageSize { get; set; } = 50;

        /// <summary>
        /// 总记录数
        /// </summary>
        public int Total { get; set; }

        /// <summary>
        /// 总页数
        /// </summary>
        public int PageCount
        {
            get
            {
                int pages = Total / PageSize;
                pages = Total % PageSize == 0 ? pages : pages + 1;
                return pages;
            }
        }

        #endregion


    }
}
