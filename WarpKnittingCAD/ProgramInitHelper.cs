using SqlSugar;
using System;
using System.Linq;
using System.Windows;
using WarpKnittingCAD.Model.Models.BaseModel;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;

namespace WarpKnittingCAD
{
    public static class ProgramInitHelper
    {
        public static void Init()
        {
            InitGlobal();
            InitDb();
        }

        /// <summary>
        /// 初始化全局系统参数赋值并获取连接字符串
        /// </summary>
        private static void InitGlobal()
        {
            GlobalData.DbType = ConfigHelper.GetConnectionString("dbType");
            GlobalData.BaseDb = ConfigHelper.GetConnectionString("BaseDb");
            SnowFlakeSingle.WorkId = ConfigHelper.GetValue("WorkerId").ToInt();
            GlobalData.OpDbModify = ConfigHelper.GetValue("OpDbModify").ToBool();

            GlobalData.Exfname = ConfigHelper.GetValue("Exfname").ToString();
            GlobalData.DecryptPassWord = ConfigHelper.GetValue("DecryptPassWord").ToString();

            GlobalData.ZkpZipPassword = ConfigHelper.GetValue("ZkpZipPassword").ToString();
            GlobalData.ZkpZipConfig = ConfigHelper.GetValue("ZkpZipConfig").ToString();
            GlobalData.ZkpZipProcess = ConfigHelper.GetValue("ZkpZipProcess").ToString();
            GlobalData.ZkZipPassword = ConfigHelper.GetValue("ZkZipPassword").ToString();
            GlobalData.ZkZipConfig = ConfigHelper.GetValue("ZkZipConfig").ToString();
            GlobalData.ZkZipProcess = ConfigHelper.GetValue("ZkZipProcess").ToString();

            // ZkPubKey：.zk 非对称信封用的 RSA-2048 公钥 XML（详见 Service\ZkKeyEnvelope.cs）。
            // 缺失容错两层：
            //   ① ?.ToString() 让"键不存在→GetValue 返 null"直接得到 null 而不 NRE；
            //   ② try-catch 兜住"config.data 母本整体缺失时 GetValue 内部抛 NRE"这条极端路径，
            //      对齐 CloudService.ResolveHmacKey 的写法，保证启动不被单个新键打瘫。
            // 真正的"配置未到位就拒绝动作"发生在 Step 6 的 FileRWProcess.WriteZKFileCore，
            // 那里会用 string.IsNullOrEmpty 判缺并明确中止导出，而不是静默写一份上位机解不开的废件。
            try { GlobalData.ZkPubKey = ConfigHelper.GetValue("ZkPubKey")?.ToString(); }
            catch { GlobalData.ZkPubKey = null; }

            GlobalData.KmoJacFileName = ConfigHelper.GetValue("KmoJacFileName").ToString();
            GlobalData.KmoElFileName = ConfigHelper.GetValue("KmoElFileName").ToString();
            //GlobalData.KmoKeyFileName = ConfigHelper.GetValue("KmoKeyFileName").ToString();

            uint ret;
            ret = GlobalData.CheckLock();

            if (ret != 0)
            {
                MessageBox.Show(
                    (String)Application.Current.FindResource("LockError"),
                    (String)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Application.Current.Shutdown();
            }
            // 狗 Login 成功后，把 SlmProcess 的狗 AES 能力注入 ZkKeyEnvelope
            // 签名本就是 byte[] -> byte[]（失败返回 null，判空由信封层负责），直接方法组转换即可
            ZkKeyEnvelope.DogEncrypt = SlmProcess.Encrypt_data_AES;
            ZkKeyEnvelope.DogDecrypt = SlmProcess.Decrypt_data_AES;
        }

        /// <summary>
        /// 对DbHelper初始化，不采用IOC方式
        /// </summary>
        private static void InitDb()
        {
            SnowFlakeSingle.WorkId = GlobalData.WorkerId;

            DbHelper.Instance.ConnectionConfigs = new ConnectionConfig()
            {
                ConnectionString = GlobalData.BaseDb,
                DbType = (DbType)Enum.Parse(typeof(DbType), GlobalData.DbType),//设置数据库的类型
                ConfigId = 0,//唯一的ID，区分多库连接
                IsAutoCloseConnection = true,//每次数据库操作（如查询、插入）完成后自动关闭数据库连接
                MoreSettings = new ConnMoreSettings()//更多设置
                {
                    IsWithNoLockQuery = true,    //为true表示可以自动删除二级缓存
                },
                AopEvents = new AopEvents   //调试SQL事件，可以删掉
                {
                    OnLogExecuting = (sql, p) =>
                    {
                    }
                },
                InitKeyType = InitKeyType.Attribute,//默认就是这个，从实体特性中读取主键自增列信息，初始化主键和自增列信息到ORM的方式
                ConfigureExternalServices = new ConfigureExternalServices()
                {
                    EntityService = (property, column) =>
                    {
                    },
                }
            };
        }

        public static void CreatDb()
        {
            Console.WriteLine($"开始检测数据库......");
            var isCreat = DbHelper.Instance.Db.DbMaintenance.CreateDatabase();
            if (isCreat)
            {
                Console.WriteLine($"检测数据库结束!");
            }
            else
            {
                throw new Exception("数据库创建失败");
            }
        }
        public static void CreatTable()
        {
            Console.WriteLine($"开始检测数据表......");
            var listTypes = GlobalData.FxAllTypes//获取所有符合条件的类型
                          .Where(a => a.Namespace != null)
                          .Where(a => a.IsNested == false && a.BaseType == typeof(DbBase))
                          .ToList() ;
            var db = DbHelper.Instance.Db;//获取数据库实例
            db.CodeFirst.SetStringDefaultLength(200).InitTables(listTypes.ToArray());//设置默认字符串长度并初始化表
            Console.WriteLine($"数据表检测结束!");
        }

        #region 自愈建表

        /// <summary>
        /// 自愈建表清单：只登记实体 Type，表结构一律由实体自身（SugarTable/SugarColumn 特性 + DbBase 基类）
        /// 定义，这里绝不重复写列清单——写两份就会漂移：实体加了字段而清单没跟上，新装库建出来的表就少
        /// 一列、老库却一切正常，又是个只在特定机器上复现的静默 bug（且同一份结构在 exe 里多一个明文副本）。
        /// ■ 纪律：新增任何 : DbBase 的实体，若它的建表还没进启动链，就在这里登记一行 Type。
        /// 原因是 CreatTable() 只挂在 ConfigDataBaseWindow 与 UserManagementWindow 的人工按钮上、
        /// 不在启动链，新实体在没人点过该按钮的库上首次查询即抛 "Table doesn't exist"，
        /// 并被调用方的 catch 吞成界面无反应（t_covertemplate 首次上线就踩了这条）。
        /// 实体日后加字段：本清单刻意跳过已存在的表，所以老库不会自动被补列，要由现场点
        /// 「初始化数据库」按钮（CreatTable 那条路会 diff 并 ALTER）或手工 ALTER 解决。
        /// </summary>
        private static readonly Type[] SelfHealEntityTypes =
        {
            //t_covertemplate：组织覆盖模板（“色号→组织库Id”清单）。全限定名，本文件未 using Models 命名空间。
            typeof(WarpKnittingCAD.Model.Models.CoverTemplate),
        };

        //进程内只跑一次，刻意不落盘：新装库/重建库都要重新建，而落盘会让新库永远不建表。
        private static bool _selfHealDone;

        /// <summary>
        /// 幂等补建缺失的业务表：首次调用按清单逐个「判存在 → 缺了才建」，成功后置位，后续直接返回。
        /// 失败只记 Warning 不上抛，也不置位（下次用到时重试）：建不成时该让调用方自己的查询
        /// 去暴露真实错误，不能把“表建不出来”升级成异常再静默吞进面板构造函数里。
        /// </summary>
        public static void EnsureSelfHealTables()
        {
            if (_selfHealDone) return;
            try
            {
                var db = DbHelper.Instance.Db;
                foreach (var entityType in SelfHealEntityTypes)
                {
                    //表名从实体特性取，绝不写字面量：字面量一旦与实体不一致，下面的判断就永远为 false，
                    //于是每次启动都对已存在的生产表调 InitTables——那才是会 ALTER 现网表的路径。
                    //签名已反射实证：EntityMaintenance.GetEntityInfo(Type) → EntityInfo.DbTableName。
                    string tableName = db.EntityMaintenance.GetEntityInfo(entityType).DbTableName;
                    //isCache 显式传 false：不能让“表不存在”这个结论被进程内缓存钉住，
                    //否则同一次运行里建表成功后仍可能判不出来、反复建表。
                    if (db.DbMaintenance.IsAnyTable(tableName, false)) continue;
                    //走到这里表一定不存在：InitTables 只会 CREATE，列集合完全由实体决定（含 DbBase 继承字段），
                    //字符串列宽取 SetStringDefaultLength(200)，与 CreatTable 建出的表同口径。
                    db.CodeFirst.SetStringDefaultLength(200).InitTables(entityType);
                }
                _selfHealDone = true;
            }
            catch (Exception ex)
            {
                //全限定 Serilog.Log：本文件 using 了 SqlSugar，与同名符号抢解析（与 PatternWindow 同口径）
                Serilog.Log.Warning(ex, "SelfHealTables 自愈建表失败，不阻断业务流程");
            }
        }

        /// <summary>
        /// 幂等同步列类型：实体 SugarColumn 的 ColumnDataType 与数据库实际类型不一致时 ALTER。
        /// InitTables 对已存在的表不会改列类型（只 CREATE 不 MODIFY），需要这条路径兜底
        /// （如 PatternInfo 从 text 升 mediumtext）。
        /// 仅 MySQL 生效（INFORMATION_SCHEMA / MODIFY COLUMN）；SQLite 下静默跳过。
        /// </summary>
        public static void EnsureColumnTypes()
        {
            try
            {
                var db = DbHelper.Instance.Db;
                // 当前只需同步 PatternDataInfo.PatternInfo（其他字段按需扩展）
                const string table = "t_patterndatainfo";
                const string column = "PatternInfo";
                const string targetType = "mediumtext";
                
                var currentType = db.Ado.GetString(
                    $"SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='{table}' AND COLUMN_NAME='{column}'");
                
                if (!string.Equals(currentType, targetType, StringComparison.OrdinalIgnoreCase))
                {
                    db.Ado.ExecuteCommand($"ALTER TABLE `{table}` MODIFY COLUMN `{column}` {targetType}");
                }
            }
            catch (Exception ex)
            {
                // SQLite 下 INFORMATION_SCHEMA 不存在会抛异常，静默跳过不阻断启动
                Serilog.Log.Warning(ex, $"EnsureColumnTypes: t_patterndatainfo.PatternInfo → mediumtext 同步失败（非 MySQL 环境可忽略）");
            }
        }

        /// <summary>
        /// 【老库缺三工位列时的自愈】t_jacbasicpatterninfo 缺 JB13/JB23/JB33 时把它们补上，范围锁死在这三列。
        ///
        /// 为什么需要它：实体 JacBasicPatternData 里这三列是无条件的 [SugarColumn]（没有任何 #if ENABLE_SGW），
        /// 所以 SqlSugar 生成的 SELECT 永远带上它们；老库升到三工位后没人补列，MySQL 就以
        /// “Unknown column 'JB13' in 'field list'”整条拒掉——哪怕表里有数据也一条取不到。2026-11-05 客户机
        /// 一上午 16 次全是这一条。而唯一会 diff 补列的 CreatTable() 挂在两个 Visibility=Hidden 的按钮上
        /// （ConfigDataBaseWindow.BtnInitDb / UserManagementWindow.refreshDataBtn，主窗口那个菜单项已整段注释），
        /// 现场没有任何 UI 出路，只能手工 ALTER——这就是本方法存在的理由。
        ///
        /// 为什么不用 CreatTable()/CodeFirst.InitTables：那条路做的是整表 diff，不只加缺列，还会按实体声明
        /// 去对齐已有列的类型与长度，“改列”和“加列”捆在一起，才是真正可能动到原有数据的来源（本文件上面
        /// 自愈清单的注释就把“对已存在表调 InitTables”标成会 ALTER 现网表的路径并刻意绕开）。这里只发
        /// ADD COLUMN，一个 MODIFY 都没有，已有 33 行的已有列一字节不碰；且补错可逆（DROP COLUMN 即回原状，
        /// 新列里只有 NULL）。
        ///
        /// 现场事实（2026-11-05 由本方法的只读前身采回，不是推测）：server=5.7.11、engine=InnoDB、rows=33、
        /// dataKB=16.0、missing=[JB13 JB23 JB33]、JB12 的 COLUMN_TYPE=varchar(200)、
        /// 账号为 GRANT ALL PRIVILEGES ON *.* TO 'root'@'localhost'（库级权限表为空正是因为授权走全局）。
        ///
        /// 只在查询之前做一次前置检查，补完当次查询即成功、无需重启：查询语句是按实体元数据生成的显式列名
        /// SELECT，进程内不缓存库表结构，所以库里多出三列后同一条语句立刻就能跑通。
        /// 绝不在本方法里抛回调用方：InitBasicPatternInfo 的既有形态是 catch 后 return null，下游靠它降级；
        /// 把补列的异常传出去会把这个形态改成“往外抛”。失败只留 Warning，仍然由 NewCreateWindow 那道守卫
        /// 弹出指名表名与缺失列的提示。
        /// </summary>
        private static bool _jacColChecked = false;   //确认不缺列或已补齐 ⇒ 之后每次进入只多一个 if，零开销
        private static int _jacColAttempts = 0;        //失败最多再试两次：库暂时不可用时不至于每次进入都敲一遍
        private const string JacBasicTable = "t_jacbasicpatterninfo";
        private static void EnsureJacBasicColumns()
        {
            if (_jacColChecked || _jacColAttempts >= 3) return;
            //SQLite 没有 INFORMATION_SCHEMA，而缺列只出现在 MySQL 现网库上；非 MySQL 直接跳过，
            //免得每次进入都留一条无意义的 Warning（EnsureColumnTypes 就是靠 catch 兜这个，噪音常驻）。
            if (GlobalData.DbType == null || !GlobalData.DbType.Contains("MySql")) return;
            _jacColAttempts++;
            try
            {
                var db = DbHelper.Instance.Db;
                string where = "TABLE_SCHEMA=DATABASE() AND TABLE_NAME='" + JacBasicTable + "'";

                //一次往返问出“这三列里已经存在哪几列”。这张表实测 13 列、结果最多三个列名，
                //离 GROUP_CONCAT 默认 1024 字节上限很远，不存在被静默截断而误判“不缺列”的风险。
                string have = db.Ado.GetString(
                    "SELECT IFNULL(GROUP_CONCAT(COLUMN_NAME),'') FROM INFORMATION_SCHEMA.COLUMNS WHERE " + where +
                    " AND COLUMN_NAME IN ('JB13','JB23','JB33')") ?? string.Empty;

                string missing = string.Empty;
                foreach (string col in new[] { "JB13", "JB23", "JB33" })
                    if (!have.Contains(col)) missing += (missing.Length == 0 ? "" : ",") + col;

                if (missing.Length == 0)
                {
                    _jacColChecked = true;    //库结构本来就齐，之后不再进来看
                    return;
                }

                //列型照抄同表 JB12 的实测定义（现场是 varchar(200)），不拿实体那句 SetStringDefaultLength(200)
                //去猜别的库——别的现场可能建的是 text。JB12 都查不出来说明这张表口径不可知，宁可放弃补列也不猜：
                //缺列的后果是弹一条提示框，猜错类型的后果是垫纱数码存不下，两者不对等。
                string colType = db.Ado.GetString(
                    "SELECT IFNULL(COLUMN_TYPE,'') FROM INFORMATION_SCHEMA.COLUMNS WHERE " + where + " AND COLUMN_NAME='JB12'");
                if (string.IsNullOrEmpty(colType))
                {
                    Serilog.Log.Warning("[ZK-COLFIX] 跳过补列：{Table} 查不到 JB12 的 COLUMN_TYPE，待补={Missing}（口径不可知时不猜类型）",
                        JacBasicTable, missing);
                    return;
                }

                //可空性固定写 NULL 而不抄 JB12：一则是与实体 [SugarColumn(IsNullable = true)] 一致，
                //二则是给已有行填非空列要么报错要么塞默认值，NULL 才是“不动原数据”的形态。
                string adds = string.Empty;
                foreach (string col in missing.Split(','))
                    adds += (adds.Length == 0 ? "" : ", ") + "ADD COLUMN `" + col + "` " + colType + " NULL";
                //三列并一条语句：只申请一次元数据锁，不分三次锁。
                //显式 ALGORITHM=INPLACE, LOCK=NONE：5.7.11 没有 8.0.12+ 的 INSTANT；万一该版本组合不接受，
                //MySQL 会直接报错拒绝执行，而不是悄悄降级成 COPY 重建表把业务锁住——失败即安全。
                string sql = "ALTER TABLE `" + JacBasicTable + "` " + adds + ", ALGORITHM=INPLACE, LOCK=NONE";

                db.Ado.ExecuteCommand(sql);
                Serilog.Log.Information("[ZK-COLFIX] 已为 {Table} 补列（列型取自 JB12={ColType}，服务器={Server}）：{Sql}",
                    JacBasicTable, colType, db.Ado.GetString("SELECT VERSION()"), sql);
                _jacColChecked = true;
            }
            catch (Exception ex)
            {
                //全限定 Serilog.Log：本文件 using 了 SqlSugar，与同名符号抢解析（与上面自愈建表同口径）
                Serilog.Log.Warning(ex, "[ZK-COLFIX] 给 {Table} 补 JB13/JB23/JB33 失败（不阻断，下游按缺数据降级）", JacBasicTable);
            }
        }

        /// <summary>
        /// 【老库缺 RowCourse 列时的自愈】t_jacbasicpatterninfo 缺 RowCourse（意匠横列数）时把它补上，范围锁死这一列。
        /// 列归属变更（2026-11-30 用户裁决）：这一列原先挂在 t_orgcodeconfig（每色一行），现改挂 t_jacbasicpatterninfo
        /// （每模板一行）——F 是花型模板级参数，不该按色存。
        /// 新列由源码侧实体声明（Model\Models\JacBasicPatternData.cs：[SugarColumn(ColumnName = "RowCourse")] public int
        /// RowCourse，未标 IsNullable）⇒ 与 JB13 同族：SqlSugar 按实体元数据生成显式列名 SELECT/INSERT，永远带上它，
        /// 老库缺列即整条被 MySQL 拒。
        /// ExtraFunc.dll 侧的 OrgCodeConfigData 曾带过同名属性（2026-11-27 反射实证），2026-11-30 新版已删
        /// （反射复核 bin\x64\Debug\ExtraFunc.dll：该类型 19 个属性里无 RowCourse）⇒ t_orgcodeconfig 不再需要这一列，
        /// 原来的补列分支一并退役；存量库里那列就算还在也只剩“没人读”的死列，同样只 ADD 不删（删列是破坏性操作）。
        /// 只 ADD COLUMN、不改列不删列；NOT NULL DEFAULT 2 让存量行天然回填为旧语义 F=2（1 格 = 2 横列），读侧零判空。
        /// 任何异常都不上抛：失败只留 Warning，仍由查询自身暴露真实错误。
        /// </summary>
        private static bool _rowColChecked = false;    //确认不缺列或已补齐 ⇒ 之后每次进入只多一个 if，零开销
        private static int _rowColAttempts = 0;         //库暂时不可用时最多再试两次，不至于每次进入都敲一遍

        /// <summary>
        /// 【补列自愈统一入口】把各表各自的 ADD COLUMN 自愈串一遍：调用方不再关心具体哪张表缺哪列。
        /// 各子方法保留独立的 once 开关与重试上限，重复调用只多一个 if；本体刻意不合并成
        /// 「表+列清单」通用驱动——JB13 组的列型要抄同表 JB12 的实测 COLUMN_TYPE（查不到即放弃不猜），
        /// RowCourse 是固定 int NOT NULL DEFAULT 2（列归属已改到同一张表，但类型来源语义仍不同质）。
        /// </summary>
        public static void EnsureSchemaColumns()
        {
            EnsureJacBasicColumns();
            EnsureRowCourseColumn();
            EnsureGuideBarsGaugeColumn();
        }

        private static void EnsureRowCourseColumn()
        {
            if (_rowColChecked || _rowColAttempts >= 3)
                return;
            //SQLite 没有 INFORMATION_SCHEMA，且缺列只出现在 MySQL 现网老库；非 MySQL 直接跳过（与 EnsureJacBasicColumns 同口径）
            if (GlobalData.DbType == null || !GlobalData.DbType.Contains("MySql"))
                return;
            _rowColAttempts++;
            try
            {
                var db = DbHelper.Instance.Db;
                //表还不存在轮不到补列：建表归 CreatTable/自愈建表那条路管（实体已带 RowCourse，新建表天然就有），这里跳过并置位
                if (!db.DbMaintenance.IsAnyTable(JacBasicTable, false))
                {
                    _rowColChecked = true; return;
                }

                string have = db.Ado.GetString(
                    "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='" + JacBasicTable +
                    "' AND COLUMN_NAME='RowCourse'");
                if (have == "1") { _rowColChecked = true; return; }

                //显式 ALGORITHM=INPLACE, LOCK=NONE：5.7 不接受会直接报错、不执行，不会静默降级成 COPY 重建把业务锁住——失败即安全
                db.Ado.ExecuteCommand("ALTER TABLE `" + JacBasicTable + "` ADD COLUMN `RowCourse` int NOT NULL DEFAULT 2, ALGORITHM=INPLACE, LOCK=NONE");
                Serilog.Log.Information("[ZK-COLFIX] 已为 {Table} 补列 RowCourse（int NOT NULL DEFAULT 2=旧行为 F=2，服务器={Server}）",
                    JacBasicTable, db.Ado.GetString("SELECT VERSION()"));
                _rowColChecked = true;
            }
            catch (Exception ex)
            {
                //全限定 Serilog.Log：本文件 using 了 SqlSugar，与同名符号抢解析（与上面自愈建表同口径）
                Serilog.Log.Warning(ex, "[ZK-COLFIX] 给 {Table} 补 RowCourse 失败（不阻断，下游按缺数据降级）", JacBasicTable);
            }
        }

        private static bool _gaugeColChecked = false;    //确认不缺列或已补齐 ⇒ 之后每次进入只多一个 if，零开销
        private static int _gaugeColAttempts = 0;         //库暂时不可用时最多再试两次
        private const string GuideBarsTable = "t_guidebarsinfo";

        /// <summary>
        /// 【老库缺「机号」列时的自愈】t_guidebarsinfo 缺 CombGauge 时把它补上，范围锁死这一列。
        /// 机号=机型库属性（0=满/1=半，默认满），不随工程文件读写。实体 GuideBarsInfo 无条件声明该列
        /// ⇒ SqlSugar 按实体元数据生成显式列名 SELECT/INSERT，永远带上它，老库缺列即整条被 MySQL 拒（同 JB13/RowCourse 族）。
        /// 只 ADD COLUMN、不改列不删列；NOT NULL DEFAULT 0 让存量行天然回填为“满”，读侧零判空。异常不上抛。
        /// </summary>
        private static void EnsureGuideBarsGaugeColumn()
        {
            if (_gaugeColChecked || _gaugeColAttempts >= 3) return;
            //SQLite 没有 INFORMATION_SCHEMA，且缺列只出现在 MySQL 现网老库；非 MySQL 直接跳过（与 EnsureJacBasicColumns 同口径）
            if (GlobalData.DbType == null || !GlobalData.DbType.Contains("MySql")) return;
            _gaugeColAttempts++;
            try
            {
                var db = DbHelper.Instance.Db;
                //表还不存在轮不到补列：建表归 CreatTable/自愈建表那条路管（实体已带 CombGauge，新建表天然就有）
                if (!db.DbMaintenance.IsAnyTable(GuideBarsTable, false))
                {
                    _gaugeColChecked = true; return;
                }
                string have = db.Ado.GetString(
                    "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='" + GuideBarsTable +
                    "' AND COLUMN_NAME='CombGauge'");
                if (have == "1") { _gaugeColChecked = true; return; }
                //显式 ALGORITHM=INPLACE, LOCK=NONE：5.7 不接受会直接报错、不执行，不会静默降级成 COPY 重建把业务锁住——失败即安全
                db.Ado.ExecuteCommand("ALTER TABLE `" + GuideBarsTable + "` ADD COLUMN `CombGauge` int NOT NULL DEFAULT 0, ALGORITHM=INPLACE, LOCK=NONE");
                Serilog.Log.Information("[ZK-COLFIX] 已为 {Table} 补列 CombGauge（int NOT NULL DEFAULT 0=满，服务器={Server}）",
                    GuideBarsTable, db.Ado.GetString("SELECT VERSION()"));
                _gaugeColChecked = true;
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "[ZK-COLFIX] 给 {Table} 补 CombGauge 失败（不阻断，下游按缺数据降级）", GuideBarsTable);
            }
        }

        #endregion
    }
}
