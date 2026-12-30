using SqlSugar;
using System;
using System.ComponentModel;
using WarpKnittingCAD.Model.Models.BaseModel;

namespace WarpKnittingCAD.Model.Models
{
    [Serializable]
    [SugarTable("t_user")]
    [Description("用户表")]
    [Tenant("0")]
    public class User : DbBase
    {

        [SugarColumn(ColumnName = "UserPermissions", Length = 50, IsNullable = true,ColumnDescription = "用户权限")]
        public string UserPermissions { get; set; }

        [SugarColumn(ColumnName = "WorkNumber", Length = 50, IsNullable = true, ColumnDescription = "用户工号")]
        public string WorkNumber { get; set; }

        [SugarColumn(ColumnName = "LoginName", Length = 50, IsNullable = true, ColumnDescription = "登录名称")]
        public string LoginName { get; set; }

        [SugarColumn(ColumnName = "Password", Length = 50, IsNullable = true, ColumnDescription = "登录密码")]
        //public string Password { get; set; } = "OGIGEcTItu17eQTh9yYygg==";//默认密码123456
        public string Password { get; set; } = "=�1I�#��7z�G�\u001d�";//默认密码123456 =�1I�#��7z�G��


        [SugarColumn(ColumnName = "UserName", Length = 50, IsNullable = true, ColumnDescription = "真实姓名")]
        public string UserName { get; set; }

        [SugarColumn(ColumnName = "Sex", Length = 2, IsNullable = true, ColumnDescription = "用户性别,0:未知，1:女，2:男")]
        [DefaultValue(0)]
        public String Sex { get; set; }

        [SugarColumn(ColumnName = "Mobile", Length = 30, IsNullable = true, ColumnDescription = "联系电话")]
        public string Mobile { get; set; }

        [SugarColumn(ColumnName = "WorkLocation", Length = 50, IsNullable = true, ColumnDescription = "工厂地点")]
        public string WorkLocation { get; set; }

        [SugarColumn(ColumnName = "DeptId", IsNullable = true, ColumnDescription = "所属部门")]
        [DefaultValue(0)]
        public string DeptId { get; set; }
        
        [SugarColumn(ColumnName = "DeptName", Length = 50, IsIgnore = true, ColumnDescription = "所属部门名称")]
        public string DeptName { get; set; }

        [SugarColumn(ColumnName = "IsLocked", Length = 1, IsNullable = true, ColumnDescription = "锁定状态,0:未锁定，1:已锁定")]
        [DefaultValue(0)]
        public int? IsLocked { get; set; }

        [SugarColumn(ColumnName = "OldPassWord", Length = 50, IsIgnore = true, ColumnDescription = "旧登录密码")]
        public string OldPassWord { get; set; }

        [SugarColumn(ColumnName = "NewPassWord", Length = 50, IsIgnore = true, ColumnDescription = "新登录密码")]
        public string NewPassWord { get; set; }

        [SugarColumn(ColumnName = "ConfirmNewPassWord", Length = 50, IsIgnore = true, ColumnDescription = "确认新密码")]
        public string ConfirmNewPassWord { get; set; }
    }
    
}



