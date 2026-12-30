#nullable enable
using SqlSugar;
using System;
using System.Linq;

namespace WarpKnittingCAD.Util.Helper
{
    /// <summary>
    /// sqlSugar帮助类
    /// </summary>
    public class DbHelper
    {
        /// <summary>
        /// 私有构造函数
        /// </summary>
        private DbHelper() { }

        /// <summary>
        /// 多库连接
        /// </summary>
        public ConnectionConfig? ConnectionConfigs { get; set; }

        /// <summary>
        /// 单实例 DbHelper
        /// </summary>
        private static DbHelper? _instance;

        /// <summary>
        /// 外部访问器 DbHelper
        /// </summary>
        public static DbHelper Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new DbHelper();
                return _instance;
            }
        }

        /// <summary>
        /// 单实例 DbHelper
        /// </summary>
        private static ISqlSugarClient _db;

        /// <summary>
        /// 外部访问器 DbHelper
        /// </summary>
        public ISqlSugarClient Db
        {
            get
            {
                if (_db == null || _db.Ado.Connection == null || _db.Ado.Connection.State != System.Data.ConnectionState.Open)
                {
                    _db = GetInstance();
                }
                return _db;
            }
        }

        /// <summary>
        /// 返回单实例对象SqlSugarScope
        /// </summary>
        /// <returns></returns>
        public SqlSugarScope GetInstance()
        {
            SqlSugarScope db = new SqlSugarScope(ConnectionConfigs);

            if (db.QueryFilter.GetFilterList?.Any() == false)
            {

            }
            db.Aop.DataExecuting = (_, entityInfo) =>
            {
                if (entityInfo.OperationType == DataFilterType.UpdateByObject)
                {
                    try
                    {
                        if (entityInfo.PropertyName == "ModifyTime")
                        {
                            entityInfo.SetValue(DateTime.Now);//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "ModifyRealName")
                        {
                            //var op = AutofacHelper.GetScopeService<IOperator>();
                            //entityInfo.SetValue(op.Property.UserName);//修改UpdateTime字段
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }
                }
                if (entityInfo.OperationType == DataFilterType.InsertByObject)
                {
                    try
                    {
                        if (entityInfo.PropertyName == "PIndex")
                        {
                            if (entityInfo.EntityValue == null || (string)entityInfo.EntityValue.GetPropertyValue("PIndex") == "null")
                                entityInfo.SetValue(1);//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "CreatorRealName")
                        {
                            //var op = AutofacHelper.GetScopeService<IOperator>();
                            //if (op != null && op.Property != null)
                            //entityInfo.SetValue("admin");//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "CreateTime")
                        {
                            entityInfo.SetValue(DateTime.Now);//修改UpdateTime字段
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }
                }
            };
            db.Aop.OnLogExecuting = (sql, pars) =>
            {

            };
            db.Aop.OnError = exp =>
            {
                var str = $"{exp.Sql}";
            };

            /*db.Aop.OnLogExecuting = (sql, p) =>
            {
                // 这里可以修改SQL语句，添加默认排序
                if (!sql.ToLower().Contains("order by"))
                {
                    sql += " ORDER BY Id DESC"; // 假设ID是你要排序的字段
                }
            };*/
            db.Aop.OnLogExecuted = (sql, p) =>
            {
                //执行时间超过30秒
                if (db.Ado.SqlExecutionTime.TotalSeconds > 30)
                {
                    //代码CS文件名
                    var fileName = db.Ado.SqlStackTrace.FirstFileName;
                    //代码行数
                    var fileLine = db.Ado.SqlStackTrace.FirstLine;
                    //方法名
                    var firstMethodName = db.Ado.SqlStackTrace.FirstMethodName;
                    string txt = $"文件名:{fileName}\r\n,代码行数:{fileLine}\r\n,方法名:{firstMethodName}\r\n,sql:{sql}\r\n,P参数:{p}";
                }
            };

            return db;
        }


        /// <summary>
        /// 返回单实例对象SqlSugarScope
        /// </summary>
        /// <returns></returns>
        public SqlSugarScope GetInstance(ConnectionConfig connectionConfig)
        {
            SqlSugarScope db = new SqlSugarScope(connectionConfig);

            if (db.QueryFilter.GetFilterList?.Any() == false)
            {

            }
            db.Aop.DataExecuting = (_, entityInfo) =>
            {
                if (entityInfo.OperationType == DataFilterType.UpdateByObject)
                {
                    try
                    {
                        if (entityInfo.PropertyName == "ModifyTime")
                        {
                            entityInfo.SetValue(DateTime.Now);//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "ModifyRealName")
                        {
                            //var op = AutofacHelper.GetScopeService<IOperator>();
                            //entityInfo.SetValue(op.Property.UserName);//修改UpdateTime字段
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }
                }
                if (entityInfo.OperationType == DataFilterType.InsertByObject)
                {
                    try
                    {
                        if (entityInfo.PropertyName == "PIndex")
                        {
                            if (entityInfo.EntityValue == null || (string)entityInfo.EntityValue.GetPropertyValue("PIndex") == "null")
                                entityInfo.SetValue(1);//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "CreatorRealName")
                        {
                            //var op = AutofacHelper.GetScopeService<IOperator>();
                            //if (op != null && op.Property != null)
                            //entityInfo.SetValue("admin");//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "CreateTime")
                        {
                            entityInfo.SetValue(DateTime.Now);//修改UpdateTime字段
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }
                }
            };
            db.Aop.OnLogExecuting = (sql, pars) =>
            {

            };
            db.Aop.OnError = exp =>
            {
                var str = $"{exp.Sql}";
            };

            /*db.Aop.OnLogExecuting = (sql, p) =>
            {
                // 这里可以修改SQL语句，添加默认排序
                if (!sql.ToLower().Contains("order by"))
                {
                    sql += " ORDER BY Id DESC"; // 假设ID是你要排序的字段
                }
            };*/
            db.Aop.OnLogExecuted = (sql, p) =>
            {
                //执行时间超过30秒
                if (db.Ado.SqlExecutionTime.TotalSeconds > 30)
                {
                    //代码CS文件名
                    var fileName = db.Ado.SqlStackTrace.FirstFileName;
                    //代码行数
                    var fileLine = db.Ado.SqlStackTrace.FirstLine;
                    //方法名
                    var firstMethodName = db.Ado.SqlStackTrace.FirstMethodName;
                    string txt = $"文件名:{fileName}\r\n,代码行数:{fileLine}\r\n,方法名:{firstMethodName}\r\n,sql:{sql}\r\n,P参数:{p}";
                }
            };

            return db;
        }

        /// <summary>
        /// 返回实例对象ISqlSugarClient
        /// </summary>
        /// <returns></returns>
        public ISqlSugarClient GetSqlSugarClient()
        {
            ISqlSugarClient db = new SqlSugarClient(ConnectionConfigs);

            if (db.QueryFilter.GetFilterList?.Any() == false)
            {

            }
            db.Aop.DataExecuting = (_, entityInfo) =>
            {
                if (entityInfo.OperationType == DataFilterType.UpdateByObject)
                {
                    try
                    {
                        if (entityInfo.PropertyName == "ModifyTime")
                        {
                            entityInfo.SetValue(DateTime.Now);//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "ModifyRealName")
                        {
                            //var op = AutofacHelper.GetScopeService<IOperator>();
                            //entityInfo.SetValue(op.Property.UserName);//修改UpdateTime字段
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }
                }
                if (entityInfo.OperationType == DataFilterType.InsertByObject)
                {
                    try
                    {
                        if (entityInfo.PropertyName == "PIndex")
                        {
                            if (entityInfo.EntityValue == null || (string)entityInfo.EntityValue.GetPropertyValue("PIndex") == "null")
                                entityInfo.SetValue(1);//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "CreatorRealName")
                        {
                            //var op = AutofacHelper.GetScopeService<IOperator>();
                            //if (op != null && op.Property != null)
                            //entityInfo.SetValue("admin");//修改UpdateTime字段
                        }
                        if (entityInfo.PropertyName == "CreateTime")
                        {
                            entityInfo.SetValue(DateTime.Now);//修改UpdateTime字段
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.Message);
                    }
                }
            };
            db.Aop.OnLogExecuting = (sql, pars) =>
            {
                //Console.WriteLine(sql);//输出sql
                //Console.WriteLine(string.Join(",", pars?.Select(it => it.ParameterName + ":" + it.Value)));//参数
                //配置开关，确定写不写
                //if (CacheHelper.Cache.ContainsKey("System_OPenWriteSql"))
                //{
                //    S_Parameter sParameter = CacheHelper.Cache.GetCache<S_Parameter>("System_OPenWriteSql");
                //    if (sParameter.Enable)
                //    {
                //sql.WriteLog($"【SQL】:{sql}", LogType.SQL);
                //sql.WriteLog($"【Param】:{string.Join(",", pars?.Select(it => it.ParameterName + ":" + it.Value)!)}", LogType.SQL);
                //    }
                //}
            };
            db.Aop.OnError = exp =>
            {
                var str = $"{exp.Sql}";
                //str.WriteLog(str, LogType.SQL, LevelEnum.Error);
            };

            /*db.Aop.OnLogExecuting = (sql, p) =>
            {
                // 这里可以修改SQL语句，添加默认排序
                if (!sql.ToLower().Contains("order by"))
                {
                    sql += " ORDER BY Id DESC"; // 假设ID是你要排序的字段
                }
            };*/
            db.Aop.OnLogExecuted = (sql, p) =>
            {
                //执行时间超过30秒
                if (db.Ado.SqlExecutionTime.TotalSeconds > 30)
                {
                    //代码CS文件名
                    var fileName = db.Ado.SqlStackTrace.FirstFileName;
                    //代码行数
                    var fileLine = db.Ado.SqlStackTrace.FirstLine;
                    //方法名
                    var firstMethodName = db.Ado.SqlStackTrace.FirstMethodName;
                    string txt = $"文件名:{fileName}\r\n,代码行数:{fileLine}\r\n,方法名:{firstMethodName}\r\n,sql:{sql}\r\n,P参数:{p}";
                    //txt.WriteLog(txt, LogType.SQL, LevelEnum.Warning);
                }
            };

            return db;
        }
    }
}
