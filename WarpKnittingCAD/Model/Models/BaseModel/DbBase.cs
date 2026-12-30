using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WarpKnittingCAD.Model.Models.BaseModel
{
    [Serializable]
    public class DbBase
    {
        /// <summary>
        /// 此处必须是无参构造函数
        /// </summary>
        public DbBase() { }

        #region 数据库字段
        /// <summary>
        /// 主键  雪花ID
        ///</summary>
        [SugarColumn(ColumnName = "Id", IsPrimaryKey = true)]
        public long Id { get; set; }

        /// <summary>
        /// 创建时间 
        ///</summary>
        [SugarColumn(ColumnName = "CreateTime", IsNullable = true, InsertServerTime = true, IsOnlyIgnoreUpdate = true)]
        public DateTime? CreateTime { get; set; } //= DateTime.Now;
        /// <summary>
        /// 创建人姓名 
        ///</summary>
        [SugarColumn(ColumnName = "CreatorRealName", IsNullable = true)]
        public string CreatorRealName { get; set; }
        /// <summary>
        /// 修改人姓名 
        ///</summary>
        [SugarColumn(ColumnName = "ModifyRealName", IsNullable = true)]
        public string ModifyRealName { get; set; }
        /// <summary>
        /// 修改时间 
        ///</summary>
        [SugarColumn(ColumnName = "ModifyTime", IsNullable = true, UpdateServerTime = true)]
        public DateTime? ModifyTime { get; set; }

        /// <summary>
        /// 排序 
        ///</summary>
        [SugarColumn(ColumnName = "PIndex", IsNullable = true)]
        public int? PIndex { get; set; }

        [SugarColumn(IsEnableUpdateVersionValidation = true)]
        public long Ver { get; set; }

        /// <summary>
        /// 是否可用 
        ///</summary>
        [SugarColumn(ColumnName = "Enable", IsNullable = true, DefaultValue = "1")]
        [Description("是否可用")]
        public bool Enable { get; set; } = true;


        /// <summary>
        ///  备注 
        ///</summary>
        [SugarColumn(ColumnName = "Remark", IsNullable = true)]
        public string Remark { get; set; }

        #endregion

        public void GetLongId()
        {
            Id = SnowFlakeSingle.Instance.NextId();
        }

    }
}
