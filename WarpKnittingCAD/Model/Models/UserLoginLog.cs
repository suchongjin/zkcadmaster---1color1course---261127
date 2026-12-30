using SqlSugar;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using WarpKnittingCAD.Model.Models.BaseModel;

namespace WarpKnittingCAD.Model.Models
{
    [Serializable]
    [SugarTable("t_userloginlog")]
    [Description("用户登录日志表")]
    public class UserLoginLog : DbBase
    {
        [SugarColumn(ColumnName = "UserId", IsNullable = true)]
        [Description("用户id")]
        [DefaultValue(0)]
        public long UserId { get; set; }

        [SugarColumn(ColumnName = "LoginName", Length = 50, IsNullable = true)]
        [Description("登录名称")]
        public string LoginName { get; set; }

        [SugarColumn(ColumnName = "WorkNumber", Length = 50, IsNullable = true)]
        [Description("用户工号")]
        public string WorkNumber { get; set; }

        [SugarColumn(ColumnName = "LastLoginTime", IsNullable = true)]
        [Description("最后登录时间")]
        public DateTime LastLoginTime { get; set; }

        [SugarColumn(ColumnName = "LoginChannel", IsNullable = true)]
        [Description("登录渠道")]
        [DefaultValue(0)]
        public int LoginChannel { get; set; }

        [SugarColumn(ColumnName = "BeginTime", IsNullable = true, IsIgnore = true)]
        [Description("开始登录时间")]
        public DateTime BeginTime { get; set; }

        [SugarColumn(ColumnName = "EndTime", IsNullable = true, IsIgnore = true)]
        [Description("结束登录时间")]
        public DateTime EndTime { get; set; }

    }
}
