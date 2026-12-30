using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Xml;
using Accord.Math;
using Microsoft.Win32;
using Newtonsoft.Json;
using Org.BouncyCastle.Utilities.Encoders;
using Serilog;
using SqlSugar.Extensions;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD
{
    public class FileRWProcess
    {
        public static MainWindow mainWin;

        // ZKP 读写共用的序列化配置：ColorDatas 走读侧双形态转换器（写紧凑 base64、读新旧自适应）。
        // 提为静态只读，保证 WriteZKPToJson 与 ReadZKProjectFile 用同一口径；只影响 ZKPFile.JacInfo.ColorDatas 一处。
        private static readonly JsonSerializerSettings ZkpJsonSettings = new JsonSerializerSettings
        {
            Formatting = Newtonsoft.Json.Formatting.Indented,
            Converters = new List<JsonConverter> { new WarpKnittingCAD.Util.ColorDatasJsonConverter() }
        };

        public static string CreateDirectory()
        {
            //获取一个临时文件夹
            string uuidN = Guid.NewGuid().ToString("N");
            string extractPath = Path.Combine(Path.GetTempPath(), uuidN);

            if (!Directory.Exists(extractPath))        //如果路径不存在
                Directory.CreateDirectory(extractPath);

            // 安全加固：KMO/ZKP/ZK 导出会写入未加密的中间 XML，将临时目录 ACL 收紧到
            // 当前用户 + SYSTEM + Administrators，防同机他用户直读工艺数据。
            // 失败时降级为保留默认继承 ACL（非 NTFS 卷/受限环境），不阻断导出。
            try
            {
                var dirSec = Directory.GetAccessControl(extractPath);
                dirSec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);   // 清除从 %TEMP% 继承的宽权限
                var currentSid = WindowsIdentity.GetCurrent().User;
                var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                // 仅当前用户完全控制（能写入/重命名/删除自己创建的目录）
                dirSec.AddAccessRule(new FileSystemAccessRule(currentSid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None, AccessControlType.Allow));
                // SYSTEM 完全控制（系统清理/杀毒软件扫描依赖）
                dirSec.AddAccessRule(new FileSystemAccessRule(systemSid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None, AccessControlType.Allow));
                // Administrators 读取+列目录（备份与合规工具）
                dirSec.AddAccessRule(new FileSystemAccessRule(adminsSid, FileSystemRights.ReadPermissions | FileSystemRights.Read,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None, AccessControlType.Allow));
                Directory.SetAccessControl(extractPath, dirSec);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to harden temp directory ACL: {Path}", extractPath);
            }

            return extractPath;
        }

        /// <summary>
        /// 删除 CreateDirectory() 建的临时目录（连内带外）。守卫齐全：空路径/已不存在直接放过；
        /// 删除抛错（被占用、杀软扫描、ACL 受限）只记 Warning 不上抛——清理绝不能打断调用方已完成的业务。
        /// 用途：把"临时目录必删"收口到唯一一处，不再依赖每个函数走到某一行才删（中途抛错或提前 return 就会漏）。
        /// </summary>
        public static void CleanupTempDir(string tmpPath)
        {
            try
            {
                if (string.IsNullOrEmpty(tmpPath)) return;
                if (Directory.Exists(tmpPath)) Directory.Delete(tmpPath, true);
            }
            catch (Exception ex) { Log.Warning(ex, "Temp dir cleanup failed: {Path}", tmpPath); }
        }

        public static byte[] StringToBytes(string input, Encoding encoding = null)
        {
            encoding ??= Encoding.UTF8; // 默认 UTF-8 编码
            return encoding.GetBytes(input);
        }

        // 方法1：UTF-8 编码（通用性强）
        public static string ByteArrayToString_UTF8(byte[] bytes)
        {
            return Encoding.UTF8.GetString(bytes).TrimEnd('\0'); // 移除末尾空字符
        }

        #region ZKP 读写(ZAYKA Project)
        /// <summary>
        /// 项目数据的读写操作（包括贾卡和垫纱数据写入Json）
        /// </summary>
        /// <returns></returns>
        public static string WriteZKPToJson()
        {
            string version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString();
            // 创建 ZKPFile 对象并初始化 FileInfo
            ZKPFile zkpfile = new ZKPFile();

            zkpfile.FileInfo = new ZKP_FileInfo()
            {
                Provider = "FUJIAN ZAYKA",
                Sw_version = "ZKCAD" + version,
                File_version = "V1.2",
                Creator = mainWin.LoggingUser.UserName,       //登录username
                CreationDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ProductName = mainWin.productName,
                MachineGauge = mainWin.machineGauge,
                MachineName = mainWin.machineName,
                PatternModel = mainWin.patternModel,
                MachineBarConfig = mainWin.machineBarConfig,
                VerDensity = mainWin.verDensity,
                HorDensity = mainWin.horDensity,
                BaseMapPath = mainWin.baseMapPath,   //底图路径（现为导入时记录的原始绝对路径，不再拷贝备份；老工程仍可能是相对名，打开处已兼容两种）
                FullWidth = mainWin.fullWidth,       //门幅(英寸)，随 .zkp 持久化，供 KMO 导出 mc_breite_zoll 与门幅校验使用
                DesignRowCourse = mainWin.designRowCourse  //意匠横列数(1/2)，ExtraFunc.dll 的 ZKP_FileInfo 提供该属性；
                                                           //老文件没这个键时反序列化成 int 默认值 0，读侧按 2 解释
            };

            List<string> jacBarEL_odd = new();
            List<string> jacBarEL_even = new();
            List<List<string>> JacBarEL = new List<List<string>>();
            List<string> jacBarELs = new();
            for (int i = 0; i < mainWin.jacBarNum; i++)
            {

#if ENABLE_SGW
                if (mainWin.machine.MachineName.EndsWith("_T"))
                {
                    // 必须每把新建一个 list：jacBarELs 声明在循环外，若只 Clear() 再 Add，
                    // JacBarEL 存的是同一个引用，各把都会指向最后一把(JB3x)的数据。
                    jacBarELs = new List<string>();
                    switch (i)
                    {
                        case 0:
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB11);
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB12);
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB13);
                            JacBarEL.Add(jacBarELs);
                            break;

                        case 1:
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB21);
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB22);
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB23);
                            JacBarEL.Add(jacBarELs);
                            break;

                        case 2:
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB31);
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB32);
                            jacBarELs.Add(mainWin.jacBasicPatternInfo.JB33);
                            JacBarEL.Add(jacBarELs);
                            break;
                    }
                }
                else
#endif
                {
                    switch (i)
                    {
                        case 0:
                            jacBarEL_odd.Add(mainWin.jacBasicPatternInfo.JB11);
                            jacBarEL_even.Add(mainWin.jacBasicPatternInfo.JB12);
                            break;

                        case 1:
                            jacBarEL_odd.Add(mainWin.jacBasicPatternInfo.JB21);
                            jacBarEL_even.Add(mainWin.jacBasicPatternInfo.JB22);
                            break;

                        case 2:
                            jacBarEL_odd.Add(mainWin.jacBasicPatternInfo.JB31);
                            jacBarEL_even.Add(mainWin.jacBasicPatternInfo.JB32);
                            break;
                    }
                }
            }
            if (mainWin.jacBarNum > 0)
            {
                zkpfile.JacInfo = new ZKP_JacInfo()
                {
                    PtnWidth = mainWin.newPtnWidth,
                    PtnHeight = mainWin.newPtnHeight,
                    JacBarNum = mainWin.jacBarNum,
                    SelectedLayoutType = (int)mainWin.selectedLayoutType,
                    JacSize = mainWin.jacSize,
                    Express = mainWin.expressList,
                    ColorDatas = mainWin.colorDatas,
                    JacBarEL_odd = jacBarEL_odd,
                    JacBarEL_even = jacBarEL_even,
                    JacBarEL = JacBarEL
                };

                zkpfile.JacSetting = new ZKP_JacSetting()
                {
                    EachJacRT = mainWin.eachJacRT_list,
                    HtinverseFlag = mainWin.HTinverseFlag,
                    OddEvenIndependentFlag = mainWin.oddEvenIndependentFlag,
                    ColorRTFlag = mainWin.RTbyColorFlag,
                    Crosspull = mainWin.crosspull_list,
                    OrgCode = mainWin.jacBasicPatternInfo.OrgCode
                };
            }
            else
            {
                zkpfile.JacInfo = new ZKP_JacInfo()
                {
                    PtnWidth = mainWin.newPtnWidth,
                    PtnHeight = mainWin.newPtnHeight,
                    JacBarNum = mainWin.jacBarNum,
                    SelectedLayoutType = (int)mainWin.selectedLayoutType,
                    JacSize = mainWin.jacSize,
                    Express = mainWin.expressList,
                    ColorDatas = null,
                    JacBarEL_odd = null,
                    JacBarEL_even = null,
                    JacBarEL = null
                };

                zkpfile.JacSetting = new ZKP_JacSetting()
                {
                    EachJacRT = mainWin.eachJacRT_list,
                    HtinverseFlag = mainWin.HTinverseFlag,
                    OddEvenIndependentFlag = mainWin.oddEvenIndependentFlag,
                    ColorRTFlag = mainWin.RTbyColorFlag,
                    Crosspull = null,
                    OrgCode = null
                };
            }
            List<List<(int, int)>> combDatas = new();
            List<string> combNames = new();
            List<List<int>> target = new();
            List<int> combOffsets = new();

            List<int> needleNum = new();
            List<List<int>> combPos = new();
            List<int> combZero = new();

            for (int i = 0; i < MainWindow.combCanvas.Count; i++)       //每种线
            {
                if (mainWin.basicCombSelects.Count == 0 || mainWin.basicCombSelects[i].PathList == null)
                {
                    continue;
                }
                combDatas.Add(MainWindow.combCanvas[i].xCombTrack);
                combNames.Add(mainWin.basicCombSelects[i].Name);
                target.Add(new List<int>());
                combOffsets.Add(MainWindow.combCanvas[i].lappingOffset);
                int xcount = mainWin.basicCombSelects[i].PathList.Count;
                for (int index = 0; index < xcount; index++)
                {
                    int color = mainWin.basicCombSelects[i].PathList[index].Color;
                    // 少梳 CreateCombFromData 按左起节点索引读取 Target，200 表示空穿。
                    if (color != -1 && (!mainWin.GroundEditorActive || color != 200))
                        target[i].Add(mainWin.GroundEditorActive ? index : xcount - index - 1);
                }
            }

            zkpfile.CombInfo = new ZKP_CombInfo()
            {
                PtnWidth = mainWin.newPtnWidth,
                PtnHeight = mainWin.newPtnHeight,
                GndBarNum = mainWin.gndBarNum,
                PtnBarNum = mainWin.ptnBarNum,
                FBarNum = mainWin.fBarNum,

                YarnDigital = MainWindow.WidenYarnDigital(combDatas, mainWin.needleBedNum),
                CombNames = combNames,
                Target = target,
                CombOffsets = combOffsets,
                NeedleNum = needleNum,
                CombPos = combPos,
                CombZero = combZero
            };

            List<(int, int)> run_in_value = new();  //待完善
            List<float> YarnDiameter = new();
            List<int> ScalerRate = new();

            zkpfile.EBCInfo = new ZKP_EBCInfo()
            {
                NeedleDiameter = mainWin.needleDiameter,
                YarnDiameter = YarnDiameter,
                ScalerRate = mainWin.scalerRate,
                Run_in_value = run_in_value
            };

            //穿经信息：把 DrawingInTable 的 [梳栉, 穿经信息] 投影为元组列表持久化（BackColor 为派生装饰色，不落盘）
            var drawList = new List<(string combs, string threadings)>();
            if (mainWin.DrawingInTable != null)
            {
                foreach (DataRow r in mainWin.DrawingInTable.Rows)
                {
                    string comb = r["梳栉"] == DBNull.Value ? "" : r["梳栉"].ToString();
                    string thred = r["穿经信息"] == DBNull.Value ? "" : r["穿经信息"].ToString();
                    drawList.Add((comb, thred));
                }
            }
            zkpfile.DrawInfo = new ZKP_DrawInfo { DrawInfo_item = drawList };

            string json = JsonConvert.SerializeObject(zkpfile, ZkpJsonSettings);

            return json;
        }

        /// <summary>
        /// 从已反序列化的 .zkp 对象里取「意匠横列数」。
        /// 判据只认 1：老文件缺键 → int 默认值 0，与显式的 2 一样都按 2 解释；
        /// 本工程 F 只允许 1 / 2，不猜别的值。
        /// 不判空：唯一调用点（MainWindow 开档 L12411）在 zkpFile==null 时早已于 L12364 中止，
        /// 且上面 L12396 已经解过 zkpFile.FileInfo.Provider，FileInfo 为空也轮不到这里。
        /// </summary>
        public static int ReadDesignRowCourse(ZKPFile zkpFile)
        {
            return zkpFile.FileInfo.DesignRowCourse == 1 ? 1 : 2;
        }

        /// <summary>
        /// 从已反序列化的 .zk 对象里取「意匠横列数」（ZK_JacInfo.RowCourse，1/2）。
        /// 与 ReadDesignRowCourse 的「缺键一律按 2」故意不同：这里把缺键显式回成 0，由调用方沿用会话现值。
        /// 原因是 .zk 的打开链仍会弹 F 选择框（OpenFile L203 判据 extension != ".zkp"），老 .zk 里没这个值时
        /// 不能拿兜底的 2 去冲掉用户刚选的档；只认 1/2，其余脏值同样回 0。
        /// </summary>
        public static int ReadZkRowCourse(ZKFile zkFile)
        {
            int rc = zkFile?.JacInfo?.RowCourse ?? 0;
            return rc == 1 || rc == 2 ? rc : 0;
        }

        /// <summary>
        /// 导出自定义项目文件
        /// </summary>
        /// <param name="path">导出文件路径</param>
        /// <param name="csCode">客户代码用于给客户定制文件格式</param>
        public static string WriteZKPFile(string path, string csCode, bool isAutoSave)
        {
            //临时目录必须删的收口放在包装层的 finally：原实现只有走到函数中段那句裸 Directory.Delete 才删，
            //而它之前的任何一步抛错（生成 JSON、AES 加密、写盘、狗内包装 key/IV、建压缩包）都会把目录留在盘上，
            //自动保存每次都走这里，等于每次异常都留一份可还原的中间产物；反过来，那句删除本身抛错还会打断
            //"报保存结果"，让调用方拿不到返回值。业务体一行没动，拆成 Core 只为让清理必经。
            string tmpPath = FileRWProcess.CreateDirectory();
            try { return WriteZKPFileCore(path, csCode, isAutoSave, tmpPath); }
            finally { CleanupTempDir(tmpPath); }
        }

        private static string WriteZKPFileCore(string path, string csCode, bool isAutoSave, string tmpPath)
        {
            //随机生成key,iv（单次调用即产出配对，取同一份；避免两次独立调用造成"看着配对实则分别随机"的误读）
            var keyAndIv = AesUtil.GenerateKeyAndIV();
            byte[] key = keyAndIv.Key;
            byte[] iv = keyAndIv.IV;
            string encryptedPath = Path.Combine(tmpPath, GlobalData.ZkpZipProcess);
            //生成工艺文件json格式
            string zkpfile = WriteZKPToJson();
            //加密工艺文件
            byte[] encrypted = AesUtil.EncryptStringToBytes_Aes(zkpfile, key, iv);
            EncryAlgorithm.WriteBinaryFile(encryptedPath, encrypted, encrypted.Length);
            //加密密钥
            byte[] encryptedKey = SlmProcess.Encrypt_data_AES(key);
            byte[] encryptedIV = SlmProcess.Encrypt_data_AES(iv);

            string configPath = Path.Combine(tmpPath, GlobalData.ZkpZipConfig);
            //保存encryptedKey,encryptedIV至config文件
            RWFile.SaveConfigFile(configPath, encryptedKey, encryptedIV);
            //待压缩文件路径
            string[] sourceFiles =
            {
                encryptedPath,
                configPath
            };

            //压缩加密文件
            bool result = RWFile.CreateEncryptedZip(path, sourceFiles, csCode);
            //同 .zk：出结果即删，不等包装层的 finally——下面失败分支的 MessageBox 是阻塞调用，
            //期间未加密的 process.bin 不该继续留在 %TEMP%。helper 对已删目录放过，故提前删与兜底并存。
            CleanupTempDir(tmpPath);
			
            //if (result && !isAutoSave)
            //    MessageBox.Show((String)Application.Current.FindResource("SaveTo") + path,
            //        (string)Application.Current.FindResource("Prompt"),
            //        MessageBoxButton.OK, MessageBoxImage.Information);
            if (!result)
            {
                MessageBox.Show((String)Application.Current.FindResource("SaveFailure"),
                    (string)Application.Current.FindResource("Error"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                //写盘失败必须让调用方看得出来。原实现无论成败都 return zkpfile（那是“即将写入的内容”，
                //与是否落盘无关），调用方据此清掉标题星号、并把这份内容当作“已落盘快照”，
                //结果是“保存失败却显示已保存”，且自动保存 diff 相等后再也不重试 —— 等于静默丢数据。
                return null;
            }
            return zkpfile;
        }

        //读取ZKP文件
        public static ZKPFile ReadPathFile(string path)
        {
            string jsonString = ReadFile(path);
            ZKPFile zkpfile = null;

            try
            {
                zkpfile = JsonConvert.DeserializeObject<ZKPFile>(jsonString, ZkpJsonSettings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            return zkpfile;
        }

        /// <summary>
        /// 读取json格式文件
        /// </summary>
        /// <param name="jsonFile"></param>
        /// <returns></returns>
        public static ZKPFile ReadZKProjectFile(string jsonFile)
        {
            ZKPFile zkpfile = null;
            try
            {
                zkpfile = JsonConvert.DeserializeObject<ZKPFile>(jsonFile, ZkpJsonSettings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return zkpfile;
        }
        #endregion

        #region ZK 读写(ZAYKA 工艺文件)
        public static string WriteZKToJson()
        {
            //本函数只被 .zk 导出链调用（WriteZKFileCore），而那条链经 FileLoadProgress.RunBusy 跑在线程池上，
            //所以进度只写 BusyPercent 这个 volatile int（后台线程只写、UI 线程只读，不碍控件），由 RunBusy 的 timer 去画。
            //起点取在调用方 RunBusy 之前那句 Pump(25) 之上，避免进度条出现可见回跳。
            Model.FileLoadProgress.BusyPercent = 28;
            string version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString();
            ZKFile zkfile = new();
            zkfile.FileInfo = new ZK_FileInfo()
            {
                Provider = "FUJIAN ZAYKA",
                Sw_version = "ZKCAD" + version,
                File_version = "V1.1",
                Creator = mainWin.LoggingUser.UserName,       //登录username
                CreationDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ProductName = mainWin.productName,
                MachineGauge = mainWin.machineGauge,
                MachineName = mainWin.machineName,
                PatternModel = mainWin.patternModel,
                MachineBarConfig = mainWin.machineBarConfig,
                PtnWidth = mainWin.totalBmpWidth,
                PtnHeight = mainWin.PtnHeightOf(mainWin.totalBmpHeight),   //落盘存花高 = 位图行 × designRowCourse
                VerDensity = mainWin.verDensity,
                HorDensity = mainWin.horDensity
            };

            #region  贾卡工艺数据
            //获取单个贾卡的扩展花宽eachJacWidth
            if (mainWin.jacBarNum > 0)
            {
                int eachJacWidth = CalcEachJacWidth(mainWin.expressList, mainWin.basicWidths);
                //记录单个贾卡的不同block花宽和
                // 【写侧根治 2026-12-08】旧写法把 jacByteDataWidth 按分块 ceiling 累加(Σ⌈bw_k×N/8⌉)，
                // 但 GetJac16radix 落盘时按总针位连续打包(⌈Σbw_k×N/8⌉)，二者在多块且各块 bw×N 非 8 整除时严格不等，
                // 历史现象：basicWidths={20,20}、jacBarNum=1 时头字段 6、真实行距 5，开档时 ExtractJacByteDatas
                // 按头字段步进 encrybytes 到第 8 行 j=2 命中 IndexOutOfRange。读侧 MainWindow.xaml.cs L14485
                // 已补反推兜底兼容旧档；本处与 KMO 侧 L1676-1679 同口径，写侧改为连续 ceiling，从此头字段 == 真实 stride。
                // _T 三工位保持 ×2 针位口径，只是不再分块取整。
                int sumofEachJac = 0;
                int sumPinWidth = 0;
                foreach (var basicWidth in mainWin.basicWidths)
                {
                    if (basicWidth <= 0)
                        continue;
                    
#if ENABLE_SGW
                    if (mainWin.machine.MachineName.EndsWith("_T"))
                    {
                        sumPinWidth += basicWidth * 2 * mainWin.jacBarNum;
                    }
                    else
#endif
                    {
                        sumPinWidth += basicWidth * mainWin.jacBarNum;
                    }
                    sumofEachJac += basicWidth;
                }
                int jacByteDataWidth = (sumPinWidth + 7) / 8;   //连续打包行距，与 GetJac16radix 落盘同口径
                //获取多个贾卡的总花宽
                int sumofRowWidth = sumofEachJac * mainWin.jacBarNum;
                //【F=1 折算】每意匠行只有 jacSignalRow 个横列，OffCode 串长也是它（MainWindow L339／L12456）；
                //原先这里传基准 jacOutRow，F=1 时 GetBytesListFromStrOffCode 按 jacOutRow 取 offCode[i]，
                //越过短串尾后在 DLL 里被 catch 弹「错误／索引超出了数组边界」并返回 null（用户 2026-12-07 实测）。
                //bin/.dzc 那条链早已传 jacSignalRow（L833-836 注释、L916-918 的 jacExportRow），本链与它对偶；
                //F=2 时 jacSignalRow == jacOutRow，逐位不变。
                int exportJacRow = mainWin.jacSignalRow;
                int rowHeight = mainWin.totalBmpHeight * exportJacRow;
                byte[] JacData = GetJac16radix(sumofRowWidth, rowHeight, exportJacRow, mainWin.jacBarNum,
                    mainWin.basicWidths, mainWin.colorDatas, mainWin.oddEvenIndependentFlag, mainWin.jacBasicPatternInfo.OrgCode,
                    mainWin.RTbyColorFlag, mainWin.eachJacRT_list);
                //【stride 权威兜底】以实际写入的字节长度为最终依据：万一 GetJac16radix 内部分块策略以后又变，
                //这里也能保证头字段和流一致。rowHeight 为 0(空贾卡/空花高)或不能整除时保持上面算出的值。
                if (rowHeight > 0 && JacData != null && JacData.Length % rowHeight == 0)
                    jacByteDataWidth = JacData.Length / rowHeight;
                string base64Str = Convert.ToBase64String(JacData);
                #endregion
                // 处理贾卡数据
                //jacBarDatas = ProcessExJacData(mainWin, mainWin.colorDatas, jacBarDatas);
                List<List<string>> jacBarELS = new();
                List<string> jacBarEL = new();
                for (int i = 0; i < mainWin.jacBarNum; i++)
                {
                    switch (i)
                    {
                        case 0:
                            jacBarEL.Clear();
                            jacBarEL.Add(mainWin.jacBasicPatternInfo.JB11);
                            jacBarEL.Add(mainWin.jacBasicPatternInfo.JB12);
#if ENABLE_SGW
                            if (mainWin.machine.MachineName.EndsWith("_T"))
                            {
                                jacBarEL.Add(mainWin.jacBasicPatternInfo.JB13);
                            }
#endif
                            jacBarELS.Add(jacBarEL);
                            break;

                        case 1:
                            jacBarEL.Clear();
                            jacBarEL.Add(mainWin.jacBasicPatternInfo.JB21);
                            jacBarEL.Add(mainWin.jacBasicPatternInfo.JB22);
#if ENABLE_SGW
                            if (mainWin.machine.MachineName.EndsWith("_T"))
                            {
                                jacBarEL.Add(mainWin.jacBasicPatternInfo.JB23);
                            }
#endif
                            jacBarELS.Add(jacBarEL);
                            break;

                        case 2:
                            jacBarEL.Clear();
                            jacBarEL.Add(mainWin.jacBasicPatternInfo.JB31);
                            jacBarEL.Add(mainWin.jacBasicPatternInfo.JB32);
#if ENABLE_SGW
                            if (mainWin.machine.MachineName.EndsWith("_T"))
                            {
                                jacBarEL.Add(mainWin.jacBasicPatternInfo.JB33);
                            }
#endif
                            jacBarELS.Add(jacBarEL);
                            break;
                    }
                }
                zkfile.JacInfo = new ZK_JacInfo()
                {
                    //RowHeight = mainWin.totalBmpHeight,
                    JacSize = mainWin.jacSize,
                    MainBlock = "a",
                    ExpressList = CustomConverter.ExpressToString(mainWin.expressList),
                    JacByteDataWidth = jacByteDataWidth,
                    JacBarNum = mainWin.jacBarNum,
                    RowCourse = mainWin.designRowCourse,        //意匠横列数(1/2)随文件落盘，与 .zkp 的 DesignRowCourse 对偶；读侧见 ReadZkRowCourse
                    SelectedLayoutType = (int)mainWin.selectedLayoutType,
                    Encoding = "Base64",
                    JacDatas = base64Str,
                    JacBarEL = jacBarELS
                };

                zkfile.JacSetting = new ZK_JacSetting()
                {
                    EachJacRT = mainWin.eachJacRT_list,
                    //HTinverse = mainWin.HTinverse_list,
                    //OrgCode = mainWin.jacBasicPatternInfo.OrgCode,
                    //CorssPull = mainWin.crosspull_list
                };
            }
            else
            {
                zkfile.JacInfo = new ZK_JacInfo()
                {
                    //RowHeight = mainWin.totalBmpHeight,
                    JacSize = mainWin.jacSize,
                    MainBlock = "a",
                    ExpressList = CustomConverter.ExpressToString(mainWin.expressList),
                    JacByteDataWidth = 0,
                    JacBarNum = mainWin.jacBarNum,
                    RowCourse = mainWin.designRowCourse,        //无贾卡也要落 F：读侧用同一份口径定档，不靠会话残值
                    SelectedLayoutType = (int)mainWin.selectedLayoutType,
                    Encoding = "Base64",
                    JacDatas = "",
                    JacBarEL = null
                };

                zkfile.JacSetting = new ZK_JacSetting()
                {
                    EachJacRT = mainWin.eachJacRT_list,
                    //HTinverse = mainWin.HTinverse_list,
                    //OrgCode = mainWin.jacBasicPatternInfo.OrgCode,
                    //CorssPull = mainWin.crosspull_list
                };
            }
            List<List<(int, int)>> combDatas = new();
            List<string> combNames = new();
            List<List<int>> target = new();
            List<int> combOffsets = new();
            for (int i = 0; i < MainWindow.combCanvas.Count; i++)       //每种线
            {
                combNames.Add(MainWindow.combCanvas[i].Name);
                combDatas.Add(MainWindow.combCanvas[i].xCombTrack);
                target.Add(new List<int>());
                combOffsets.Add(MainWindow.combCanvas[i].lappingOffset);
                int xcount = mainWin.basicCombSelects[i].PathList.Count;
                for (int index = 0; index < xcount; index++)
                {
                    int color = mainWin.basicCombSelects[i].PathList[index].Color;
                    // 少梳 CreateCombFromData 按左起节点索引读取 Target，200 表示空穿。
                    if (color != -1 && (!mainWin.GroundEditorActive || color != 200))
                        target[i].Add(mainWin.GroundEditorActive ? index : xcount - index - 1);
                }
            }
            
	        zkfile.CombInfo = new ZK_CombInfo()
	        {
                CombNames = combNames,
                GndBarNum = mainWin.gndBarNum,
	            PtnBarNum = mainWin.ptnBarNum,
	            FBarNum = mainWin.fBarNum,
                CombOffsets = combOffsets,
                Target = target,
                YarnDigital = MainWindow.WidenYarnDigital(combDatas, mainWin.needleBedNum),
	        };
            
            //位图数据已打包完，下面这步序列化（缩进 + 整幅 base64）自身也吃时间，故把 74 报在它之前
            Model.FileLoadProgress.BusyPercent = 74;
            return JsonConvert.SerializeObject(zkfile, Newtonsoft.Json.Formatting.Indented);
        }

        /// <summary>
        /// 【取数段】把画布/工艺参数取成工艺 json 串。整段读的是 mainWin 上的活对象（colorDatas / OrgCode /
        /// expressList / 机型与门幅参数…），所以调用方必须用 FileLoadProgress.RunBusy（等待期间禁用主窗）跑，
        /// 保证一次导出取到的是同一份快照。返回 null = 公钥缺失，此时绝不落“上位机永远解不开”的半残件。
        /// </summary>
        public static string PrepareZKJson()
        {
            //【前置闸门】TLV 信封需要 config.data 里的 RSA 公钥才能写出上位机可解的 entry[0]；
            //检查必须赶在十几秒取数之前，别白跑一趟（提示弹框由调用方弹）。
            if (string.IsNullOrEmpty(GlobalData.ZkPubKey))
            {
                Log.Error("导出中止：config.data 未配置 ZkPubKey，请先更新 config.data");
                return null;
            }
            return WriteZKToJson();
        }

        /// <summary>
        /// 【收尾段】AES → process.bin → 双信封 → config blob → 压缩落盘。输入只有已经冻结成字符串的 json
        /// 与两个路径，实测这段对 mainWin 的引用为 0 处，所以不必再锁界面，可由 FileLoadProgress.RunTail 后台跑。
        /// 这段不再回报 BusyPercent（原因见 WriteZKFileCore 开头），进度条停在取数段末尾的 74，直到调用方 Pump(92)。
        /// 临时目录的删除仍收口在本函数的 finally（拆 Core 只为让清理必经）。
        /// </summary>
        public static bool WriteZKFileTail(string path, string csCode, string zkfile)
        {
            string tmpPath = FileRWProcess.CreateDirectory();
            try { return WriteZKFileCore(path, csCode, tmpPath, zkfile); }
            finally { CleanupTempDir(tmpPath); }
        }

        /// <summary>
        /// 导出自定义工艺文件（取数+收尾一体的同步版，行为与拆分前逐字一致）
        /// </summary>
        /// <param name="path">导出文件路径</param>
        /// <param name="csCode">客户代码用于给客户定制文件格式</param>
        public static bool WriteZKFile(string path, string csCode)
        {
            //同 WriteZKPFile：临时目录的删除收口在 WriteZKFileTail 的 finally。.zk 中间件的 key/IV 包装已从
            //"随包 DLL 里 public 的 XOR 算法"换成"RSA-OAEP + 狗内 AES 双信封"（见 WriteZKFileCore），
            //盘上残留不再能被拿到安装目录的人离线还原；清理仍保留作纵深防御
            //（本机狗在线期间 config.bin 的狗包 entry[1] 仍是可用的解密通道）。业务体不动，拆 Core 只为让清理必经。
            //现在多一个 bool 返回值：原来弹框写在本函数体内，摆到线程池跑就不合适了，
            //弹框全部上移到调用方（MainWindow 的 .zk 与自定义格式分支），此处只负责报成败。
            //本体只是“取数→收尾”两步的薄封装：MainWindow 的两个 .zk 分支已改成分开调
            //PrepareZKJson（RunBusy，锁窗保快照）+ WriteZKFileTail（RunTail，不禁窗），这里留着给其它一体调用方。
            return WriteZKFileTail(path, csCode, PrepareZKJson());
        }
        
        private static bool WriteZKFileCore(string path, string csCode, string tmpPath, string zkfile)
        {
            //【取数缺失闸门】公钥检查已上移到 PrepareZKJson（要赶在十几秒取数之前拦住），
            //zkfile 为 null 就是从那条路回来的：此处照旧报失败，不碰任何加密落盘。
            if (zkfile == null) return false;
        
            //随机生成key,iv（单次调用即产出配对，取同一份；避免两次独立调用造成"看着配对实则分别随机"的误读）
            var keyAndIv = AesUtil.GenerateKeyAndIV();
            byte[] key = keyAndIv.Key;
            byte[] iv = keyAndIv.IV;
            string encryptedPath = Path.Combine(tmpPath, GlobalData.ZkZipProcess);
            //加密工艺文件（process.bin 层完全不变：仍是 session key 的 AES-CBC）
            //【本段故意不再回报 BusyPercent】BusyPercent 全项目只有一个格子，本函数现在跑在 RunTail 里、等待期间主窗口可用，
            //再写 78/84/88 就会跟“收尾那 1.5s 里用户又点开的另一个 RunBusy 流程”互顶（那边入口清零、这边又把它顶回去），
            //进度条还可能被那边的 finally Close() 收掉后被本方的泵画回来。删掉之后界面表现是：百分比停在取数段末尾的 74，
            //到调用方 Pump(92) 才接着爬。不锁窗之后靠百分比证明“没卡死”本来就是多余要求，产物与耗时都不受影响。
            //（重入那一趟仍走 RunBusy 整段锁窗，同样停在 74：那条路只在连续两次导出时出现，少三格进度不值得把并发互顶换回来。）
            byte[] encrypted = AesUtil.EncryptStringToBytes_Aes(zkfile, key, iv);
            EncryAlgorithm.WriteBinaryFile(encryptedPath, encrypted, encrypted.Length);

            //key/IV 包装改走"非对称信封 + TLV 头"（Service\ZkKeyEnvelope.cs + Service\RwFileBlobAdapter.cs，
            //替代旧 EncryAlgorithm.EncryByteToByte → RWFile.SaveConfigFile 的 32/16 定长槽路径，
            //根治"33B 包装被定长槽截尾 1B → 读侧解出 31B 触发 CryptographicException"的缺陷）：
            //同一把 key||iv 写两份包装——entry[0]=RSA-OAEP(公钥) 供上位机，entry[1]=狗内 AES 供 ZKCAD 自开自己的 .zk。
            string configPath = Path.Combine(tmpPath, GlobalData.ZkZipConfig);
            try
            {
                byte[] configBlob = ZkKeyEnvelope.WrapForZk(key, iv, GlobalData.ZkPubKey);
                RwFileBlobAdapter.WriteConfigBlob(configPath, configBlob);   //原子写：.tmp → File.Replace
                Array.Clear(configBlob, 0, configBlob.Length);               //blob 含狗包，本机狗在即可解出 SK，用完即清
            }
            catch (Exception ex)
            {
                Log.Error(ex, ".zk 导出中止：密钥信封打包或 config blob 落盘失败（提示弹框由调用方弹）");
                return false;
            }
            finally
            {
                //session key/iv 已被两份包装接管，明文副本即刻清除（旧路径从未做这一步）
                Array.Clear(key, 0, key.Length);
                Array.Clear(iv, 0, iv.Length);
            }

            //待压缩文件路径
            string[] sourceFiles =
            {
                encryptedPath,
                configPath
            };

            //压缩加密文件
            bool result = RWFile.CreateEncryptedZip(path, sourceFiles, csCode);
            //出结果后立刻删临时目录，不等包装层的 finally：下面两个 MessageBox.Show 是阻塞调用，
            //只靠 finally 的话，目录里的 config.bin/process.bin 会在"导出成功/失败"对话框挂着的整个
            //期间留在 %TEMP%（这就是用户能看到的残留窗口）。CleanupTempDir 遇"目录已不存在"直接放过，
            //所以这里的提前删与 finally 的兜底并存不冲突：中途抛错的路径仍由 finally 必清。
            //（原先此处的删除只挂在包装层，注释写的是"异常与正常都必经"，那是对的但不够早。）
            CleanupTempDir(tmpPath);

            //成败不再在本函数内弹框（要摆到线程池跑，弹框必须留在 UI 线程），只回给调用方。
            return result;
        }

        public static ZKFile ReadZKFile(string jsonFile)
        {
            ZKFile zkfile = null;
            try
            {
                zkfile = JsonConvert.DeserializeObject<ZKFile>(jsonFile);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, (string)Application.Current.FindResource("Error"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return zkfile;
        }
        #endregion

        #region TxtFile 读写
        //读取文本文件
        public static string ReadFile(string path)
        {
            FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read);
            StreamReader sr = new StreamReader(fs, Encoding.UTF8);
            string json = sr.ReadToEnd();
            sr.Close();
            fs.Close();
            return json;
        }
        //写入文本文件
        public static void WriteFile(string path, string content)
        {
            StreamWriter sw = new StreamWriter(path, false);     //true追加，false覆盖。没有自动新建
            sw.Write(content);
            sw.Flush();
            sw.Close();
        }
        #endregion

        #region BIN/DZC/SZC/sc3/sjk 读写
        /// <summary>
        /// 解 BIN 行数据时捕获到的异常文本（null=本轮没出错）。
        /// 原先 ProcessJacRowData 的 catch 在解码现场直接 MessageBox.Show，而这段解码现在会被
        /// FileLoadProgress.RunBusy 挪到线程池上跑——工作线程里弹模态框既没有 owner，又要依赖
        /// Application.Current.FindResource 的跳线程行为，未实测不可依赖；所以改成只记录，
        /// 由仍在 UI 线程的调用方（打开工艺文件那个 case）在 RunBusy 返回后补弹，文案与时机不变。
        /// </summary>
        public static string LastDecodeError;
        /// <summary>
        /// 读取BIN file, 包括BIN/DZC/SZC/sc3/sjk文件
        /// </summary>
        /// <param name="binFile">输出binFile对象</param>
        /// <param name="byte_jacData">byte数组类型的贾卡数据</param>
        /// <param name="dataOffset">pj3文件的偏移量</param>
        /// <param name="sjkFileFlag">sjk文件标志</param>
        /// <param name="readJacBarNum">行内数据按“几把贾卡”去解；0=沿用 mainWin.jacBarNum。
        /// 只改分把口径，不改行距——行距恒由 binFile.rowWidth 换算（见下面 jacByteDataWidth），
        /// 所以调用方要“只取前一半花宽”时应把 rowWidth 保持原值、把数传大，绝不能把 rowWidth 减半：
        /// 那会让行距跟着减半、每行读到上一行的尾巴，整幅斜切。.szc 单贾卡解半幅时传 1（只取前半把）即用此参数。</param>
        /// <returns></returns>
        public static BINFile ReadBINFile(BINFile binFile, byte[] byte_jacData, byte dataOffset, bool sjkFileFlag, int readJacBarNum = 0)
        {
            int jacByteDataWidth;   //贾卡花宽换算的字节数

            if (binFile.rowWidth % 8 != 0)
                jacByteDataWidth = (binFile.rowWidth / 8 + 1);
            else
                jacByteDataWidth = (binFile.rowWidth / 8);

            binFile.jac_dataLength = jacByteDataWidth;

            // 分把口径：调用方指定优先，未指定沿用工程当前把数——其余格式（.dzc/.bin/.sc3/.pj3/.sjk）与今天逐字一致。
            int barNumForRead = readJacBarNum > 0 ? readJacBarNum : mainWin.jacBarNum;
            // 【F=1 起效的关键一处】第三个实参由基准 jacOutRow 改为 jacSignalRow，与导出侧严格对偶：
            // MakeBinFromimgIndexData 那边传的就是 jacExportRow = jacSignalRow（本文件 L1116-1135），
            // 即文件里「每意匠行占几个横列」= jacSignalRow。读侧再传基准值就等于按双倍行距去分组
            // （specs §F=1 导入侧口径债里记的那条"未核"，本轮按用户 2026-11-26「可选且生效」裁决接上）。
            // F=2 时 jacSignalRow == jacOutRow ⇒ 本行恒等，平铺那族既有行为逐位不变。  //RWFile
            // 【BIN 解码链已整体搬入 ExtraFunc.dll】本地不再留 GetBINJacData / ProcessJacRowData(BINFile) / _1(7 参) / _sjk。
            // 必须写 RWFile. 限定名：宿主自己曾有同名同签名的 static GetBINJacData，裸名会绑回本程序集那一份
            //（导出全 0 那次就是这么丢绑定的）。onProgress 把 DLL 里每行一次的进度算术交回 FileLoadProgress.BusyPercent
            //（本段占 26→42）；onError 把解码异常文本交回 LastDecodeError，由仍在 UI 线程的调用方补弹——DLL 侧已无 MessageBox。
            LastDecodeError = null;         //原先由 ProcessJacRowData 第一行清，语义逐字不变：避免上一文件的错漏到这一次
            binFile = RWFile.GetBINJacData(binFile, barNumForRead, mainWin.jacSignalRow, mainWin.basicWidths,
                jacByteDataWidth, byte_jacData, dataOffset, sjkFileFlag, mainWin.isTripleStation,
                p => Model.FileLoadProgress.BusyPercent = p,
                e => LastDecodeError = e);
            return binFile;
        }

        //【CalculateYValue / GetColorValue / ColorValueMap 已随 BIN、MC 两条解码链一起搬进 ExtraFunc.dll 的 RWFile】
        //  本文件内已无调用者（MainWindow 里那份 GetColorValue 是 KMO 链自己的副本，不受影响），所以本地这份删除。
        /// <summary>
        /// 按扩展表达式计算单个贾卡的花宽：Σ basicWidths[letter] * repeat（与幅宽扩展窗口 TotalWidthText 同源）。
        /// expressList 为空时返回 0；对 letter 索引做上下界防御。
        /// </summary>
        public static int CalcEachJacWidth(List<(string letter, int repeat)> expressList, int[] basicWidths)
        {
            int width = 0;
            foreach (var expressData in expressList)
            {
                int imageIndex = CustomConverter.LetterToInt(expressData.letter) - 1;
                // 防御性检查
                if (imageIndex < 0 || imageIndex >= basicWidths.Length)
                    continue;

                width += basicWidths[imageIndex] * expressData.repeat;
            }
            return width;
        }

        /// <summary>
        /// 写BIN file，包括BIN/DZC/SZC/sc3文件
        /// 以所有贾卡图拼接的宽度计算，以及做RT处理
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        public static bool WriteBINFile(string path)
        {
            bool result;
            //双针床【单贾卡】机型导 .szc：排列公式要再 ×2 —— 该把贾卡的排列按公式多铺一遍，花宽、文件头 rowWidth、数据列数三者同步翻倍。
            //范围已按裁决收窄：只有 针床=双针床 且 贾卡把数=1 才乘；双针床双贾卡/三贾卡保持单倍（它们的花宽已按把数横向铺开，再乘就成了双倍花宽）。
            //判据不另造：针床用 Global_BTYPE.BTYPE_DNB（同本文件 L2197 的 SetJacOutRow 分支），把数用 mainWin.jacBarNum（存的是“把数”非根数，见 MainWindow L11439）。
            //只在这里放大 repeat，绝不就地改 mainWin.expressList：它同时被幅宽扩展窗口显示、导出门幅校验(MainWindow L14803)、
            //KMO 的 ELExt(L2962) 与 .zk/.zkp 保存(L415/L494)消费，改原值会污染这些链路（快照副本的写法与 L2234 同惯例）。
            //必须是"放大公式"而不是"直接给 rowWidth 乘 2"：MakeBinFromimgIndexData 里 jacBarNum = rowWidth / eachJacWidth 是反推的，
            //且数据列数由同一个 expressList 的三重循环生成、按 hei*rowWidth + w 索引；只改宽度会让文件头虚报而数据没跟上。
            //.sc3/.sjk 属 2*4 三贾卡口径（按扩展名推机型见 MainWindow L11260-L11272），本就不在 ×2 范围内；.sjk 还走 WriteSJKFile（打包在 ExtraFunc.dll 内）。
            List<(string letter, int repeat)> exportExpressList =
                Path.GetExtension(path).ToLower() == ".szc"
                && mainWin.needleBedNum == Global_BTYPE.BTYPE_DNB
                && mainWin.jacBarNum == 1
                ? mainWin.expressList.Select(x => (x.letter, x.repeat * 2)).ToList()
                : mainWin.expressList;
            //获取单个贾卡的扩展花宽eachJacWidth
            int eachJacWidth = CalcEachJacWidth(exportExpressList, mainWin.basicWidths);
            //获取多个贾卡的总花宽
            int rowWidth = eachJacWidth * mainWin.jacBarNum;
            // 【半机号贾卡 .szc 导出】按贾卡组序给出每把是否半机号，传给 MakeBinFromimgIndexData 让奇数列镜像偶数列；满机号组恒 0、逐字节不变。
            int[] halfGaugeJac = mainWin.BuildHalfGaugeJacFlags();
            // 【F=1 导出按信号行数折算】这里的 jacExportRow 是下面两个导出函数的「横列数」实参，函数内部拿它
            // 一致地做三件事：OffCode 展开字节数（GetBytesListFromStrOffCode 的循环上界与数组长度）、
            // 每意匠行的 RT 循环上界与规则选择（switch(jacOutRow) case 2/4/8）、提点工艺前后床的字符分组
            // （==4 取 OffCode[0..3]、==8 取 OffCode[0..7]）。改成 jacSignalRow 后这四件事一起跟着减半、
            // 内部彼此自洽：F=2 时 jacSignalRow == jacOutRow ⇒ 逐位不变；F=1 时串长与它相等，不再越界。
            // rowHeight = totalBmpHeight × jacExportRow 恒等（F=1「花高×基准/2」＝F=2「花高/2×基准」），
            // 即工艺文件的总横列规模不变，只是每意匠行的横列数减半、意匠行数翻倍 —— 与「一格颜色＝一个横列」对齐。
            // _T 三工位按 D9 甲「链块保持两横列」继续用基准 jacOutRow，本轮不动其语义。
            int jacExportRow = mainWin.jacSignalRow;
            int rowHeight;
#if ENABLE_SGW
            if (mainWin.machine.MachineName.EndsWith("_T"))
            {
                rowHeight = mainWin.totalBmpHeight * jacExportRow;
                // 【2026-12-03 已搬迁】计算体在 ExtraFunc.dll 的 RWFile.MakeSGWBinFromimgIndexData（离线 960 例中 272 例落盘字节逐位一致，含 _T/提点/双贾卡）。
                // 末尾两个实参就是原函数体内直接读的宿主状态，表达式逐字照搬：patternModel（提点工艺判据）、jacOutRow（机型基准 2/4/8）。
                result = RWFile.MakeSGWBinFromimgIndexData(path, rowWidth, rowHeight, eachJacWidth, jacExportRow, exportExpressList,
                    mainWin.basicWidths, mainWin.colorDatas, mainWin.oddEvenIndependentFlag, mainWin.jacBasicPatternInfo.OrgCode,
                    mainWin.RTbyColorFlag, mainWin.eachJacRT_list, mainWin.patternModel, mainWin.jacOutRow);
            }
            else
            {
                rowHeight = mainWin.totalBmpHeight * jacExportRow;
                result = RWFile.MakeBinFromimgIndexData(path, rowWidth, rowHeight, eachJacWidth, jacExportRow, exportExpressList,
                    mainWin.basicWidths, mainWin.colorDatas, mainWin.oddEvenIndependentFlag, mainWin.jacBasicPatternInfo.OrgCode,
                    mainWin.RTbyColorFlag, mainWin.eachJacRT_list, mainWin.patternModel, mainWin.jacOutRow,
                    p => Model.FileLoadProgress.BusyPercent = p, halfGaugeJac);
            }
#else
            rowHeight = mainWin.totalBmpHeight * jacExportRow;
            result = RWFile.MakeBinFromimgIndexData(path, rowWidth, rowHeight, eachJacWidth, jacExportRow, exportExpressList,
                mainWin.basicWidths, mainWin.colorDatas, mainWin.oddEvenIndependentFlag, mainWin.jacBasicPatternInfo.OrgCode,
                mainWin.RTbyColorFlag, mainWin.eachJacRT_list, mainWin.patternModel, mainWin.jacOutRow,
                p => Model.FileLoadProgress.BusyPercent = p, halfGaugeJac);
#endif
            return result;
        }

        // 【2026-12-03 已搬迁】_T 三工位 .szc 生成函数 MakeSGWBinFromimgIndexData 的活版只在 ExtraFunc.dll 的
        // RWFile.MakeSGWBinFromimgIndexData（14 参，宿主状态 patternModel / 机型基准 jacOutRow 改为实参注入）一份，
        // 本副本（连同 #if ENABLE_SGW 包裹）已删净，调用点见上方 WriteBINFile 的 _T 分支。
        // 依据：离线 harness 以宿主原件为基准、同输入差分 960 例全等，其中 272 例落盘字节逐位一致
        // （维度 triple136 / custom32 / ext136 / oddEven136 / rtColor136 / bar2-160），同抛组异常类型两侧逐类对称。
        // 三态解码器副本同步删净，唯一活版为 DLL 侧独立名 RWFile.GetBytesListFromStrOffCodeSGW
        // （两态版 RWFile.GetBytesListFromStrOffCode 语义不同，不可互替）。

        // 【2026-12-02 已搬迁】下面这份 MakeBinFromimgIndexData 的活版已整体覆盖 ExtraFunc.dll 里那份 12 参数旧版
        // （RWFile.MakeBinFromimgIndexData）：宿主状态改成实参注入 patternModel / 机型基准 mainWin.jacOutRow / 进度回调 onPercent，
        // 离线差分 1040 例落盘字节逐位一致（含提点工艺 440 例、RT 按把回绕 360 例、ReorderString 360 例）后删净本副本。

        // 此处原本是宿主自己的三态解码器副本（'0'→(1,1) / '1'→(0,1) / '2'→(0,0)，每字符 2 位），已于 2026-12-03 删净。

        /// <summary>
        /// 导出sjk工艺文件
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        public static bool WriteSJKFile(string path)
        {
            bool result;
            int eachJacWidth = 0;
            //获取单个贾卡的扩展花宽eachJacWidth
            foreach (var expressData in mainWin.expressList)
            {
                int imageIndex = CustomConverter.LetterToInt(expressData.letter) - 1;
                // 防御性检查 
                if (imageIndex < 0)
                    continue;

                eachJacWidth += mainWin.basicWidths[imageIndex] * expressData.repeat;
            }
            //获取每个贾卡的花宽
            int rowWidth = eachJacWidth;
            int rowHeight = mainWin.totalBmpHeight * mainWin.jacSignalRow;

            result = RWFile.MakeSJKFromimgIndexData(path, rowWidth, rowHeight, eachJacWidth, mainWin.jacSignalRow, mainWin.expressList,
                mainWin.basicWidths, mainWin.colorDatas, mainWin.jacBarNum, mainWin.oddEvenIndependentFlag, mainWin.jacBasicPatternInfo.OrgCode,
                mainWin.RTbyColorFlag, mainWin.eachJacRT_list);
            return result;
        }
#endregion

        #region JZC 读写
        /*
         * jzc 文件格式（《jzc格式数据类型.xlsx》原文 + KSJ4-2.jzc 逐字节实证，一律小端）：
         *   文件头 9B    ："jzc" + uint16 版本(当前为1) + uint32 文件主体解压后的字节数
         *   文件主体     ：RLE 压缩（解压算法见对方提供的 解压.c，本区压缩器是它的逆运算）
         *   文件结束标识 ："jzc" 3B
         * 主体解压后 = 分区索引表 + 分区数据（基本信息1个 + 每片贾卡1个 + 每把梳栉链块1个）：
         *   索引表：uint16 分区数量 + 每分区[uint8 类型(0基本/1贾卡/2链块) + uint32 分区长度]
         *   类型0 基本信息 29B：uint32 花高(横列数量) + uint32 花宽(针数) + uint8 单双针床(1/2) + byte[20] 机器型号(ASCII零填充)
         *          花高取的是 CAD 花高（意匠行数 × designRowCourse，即 PtnHeightOf），不是 bin 的信号行数——1*4/2*4 档后者是前者两倍。
         *   类型1 贾卡    ：uint32 贾卡偏置行数 + uint32 贾卡花型宽度(一把贾卡的针数) + uint8[] 位图(偏置行数*ceil(宽度/8)，
         *                   从左向右按位填贾卡信号，宽度非 8 的倍数时多余的位补 0)
         *   类型2 链块    ：uint32 链块个数 + uint16[]（1-0/1-2 依次存 1、0、1、2）
         * 样本 KSJ4-2.jzc(237B，主体解压后 196B)：花高4 / 花宽16 / 单针床 / "KSJ4/2"；
         *   2 片贾卡各 8 行(=花高×2)且同一横列的两行逐位相同；6 把梳栉链块各 4 个数码。
         * 花宽取的是「一把贾卡的针数」而非所有贾卡拼接宽度——样本 2 片贾卡、花宽仍是 16，实测坐实。
         * 导入侧（ReadJZCFile + MakeBinFromJZCInfo，两者现居 ExtraFunc.dll 的 RWFile）不重写取数：解容器→合成带 4B 头的标准 BIN 缓冲→
         * 走 .bin/.dzc/.szc 那一条既有解码链，贾卡位图与 BIN 位图本就是同一套位定义
         * （1bit/针、8针/字节、MSB first，见 MakeBinFromimgIndexData 的打包循环）。
         * 三工位不在格式内（位图只有 1bit/针，容不下 H/T1/T2 三态），导出与导入两侧都拒。
         */
        //【jzc 的格式代码（RLE 压缩/解压、容器解析、BIN 合成、写侧封包、链块展开与比对）已整体搬入 ExtraFunc.dll 的 RWFile（#region RW_JZC）】
        //  本文件的 jzc 区只剩要碰宿主状态的 WriteJZCFile（取数 MakeBinFromimgIndexData + 从 mainWin 凑实参）；
        //  所有格式函数一律写 RWFile. 限定名。
        //  搬前离线比对（宿主原件 vs DLL 副本，同一份输入）：读侧——容器解析 15206 项断言全等、合成缓冲 1157 组
        //  逐字节全等、23 例畸形容器 + 9 例文件级破坏共 28 组守卫一致（同 null / 同异常）；
        //  写侧——457 组封包中 431 组真落盘逐字节全等（其余 26 组两侧同败）、BusyPercent 终值与进度阶梯全等、
        //  BuildJzcCombNumbers 248 组全等、链块告警 42 条（含结构化属性与异常兜底）逐字全等。

        /// <summary>
        /// 导出 jzc 工艺文件。贾卡信号的取数完全复用 MakeBinFromimgIndexData（与 .dzc/.szc/.sc3 同一条已验证的
        /// OffCode/RT/扩展公式链路）：先写成临时 BIN，再把它按把切片、按横列复制展开成 jzc 的贾卡分区，
        /// 本函数不重写一遍扫描逻辑，避免两处取数漂移。
        /// </summary>
        public static bool WriteJZCFile(string path)
        {
            if (mainWin == null || mainWin.jacBasicPatternInfo == null || mainWin.jacBasicPatternInfo.OrgCode == null)
                return false;

            // 三工位（_T）机型的贾卡信号是 2bit/列（H=11 / T1=01 / T2=00，见 MakeSGWBinFromimgIndexData），
            // 而 jzc 的贾卡位图按 xlsx 只有 1bit/针，没有地方承载第三个状态 ⇒ 宁可不导，
            // 判据与 WriteBINFile 的 _T 分支同源（机名后缀）。
            if (mainWin.machine != null && !string.IsNullOrEmpty(mainWin.machine.MachineName)
                && mainWin.machine.MachineName.EndsWith("_T"))
                return false;

            int eachJacWidth = CalcEachJacWidth(mainWin.expressList, mainWin.basicWidths);
            int jacBarNum = mainWin.jacBarNum;
            if (eachJacWidth <= 0 || jacBarNum <= 0 || mainWin.totalBmpHeight <= 0)
                return false;
            int jacExportRow = mainWin.jacSignalRow;
            int rowWidth = eachJacWidth * jacBarNum;
            // 【导出进度回报】本函数的写盘内核在线程池里跑（MainWindow 的 .jzc 分支走 FileLoadProgress.RunBusy），
            // 下面按段把完成度写进 BusyPercent：只碰一个 static int，不碰控件，故无线程亲和问题。
            // 两个量纲必须分开，共用一个变量会静默出错：
            //   binRows  —— 喂给 MakeBin 的「横列数」实参，只允许是 totalBmpHeight × jacSignalRow（与 WriteBINFile 的 rowHeight 同口径）。
            //              被调方第一句就是 rowHeight / jacOutRow 反推意匠行数，塞进 CAD 花高会让它只扫到半幅位图，
            //              而产出行数正好等于传入值、下面的长度校验照样放行。
            //   ptnHeight —— jzc 基本信息的「花高」= CAD 花高，一律走 PtnHeightOf（仓内不变量，不许再写裸 ×designRowCourse）。
            // 1*4/2*4 档 binRows == 花高×2（每横列 2 个信号行），1*2/2*2 档 binRows == 花高，换算见下面 rowsPerBinRow。
            int binRows = mainWin.totalBmpHeight * jacExportRow;
            int ptnHeight = mainWin.PtnHeightOf(mainWin.totalBmpHeight);     // = 横列数量 = jzc 的「花高」

            // 与 .szc 不同，这里不做「双针床单贾卡排列×2」的放大：jzc 每片贾卡自带宽度字段，
            // 那个 ×2 只是为了给 bin 容器凑出一个两倍宽的 rowWidth，搬进 jzc 会变成两片区、花宽也翻倍。
            byte[] binBytes;
            string tmpPath = CreateDirectory();
            try
            {
                string tmpBinPath = Path.Combine(tmpPath, "jzc_tmp.bin");
                if (!RWFile.MakeBinFromimgIndexData(tmpBinPath, rowWidth, binRows, eachJacWidth, jacExportRow, mainWin.expressList,
                    mainWin.basicWidths, mainWin.colorDatas, mainWin.oddEvenIndependentFlag, mainWin.jacBasicPatternInfo.OrgCode,
                    mainWin.RTbyColorFlag, mainWin.eachJacRT_list, mainWin.patternModel, mainWin.jacOutRow,
                    p => Model.FileLoadProgress.BusyPercent = p))
                    return false;
                binBytes = File.ReadAllBytes(tmpBinPath);
            }
            finally
            {
                CleanupTempDir(tmpPath);
            }
            Model.FileLoadProgress.BusyPercent = 82;

            // 针床标志与 Global_BTYPE 同值，直接落文件（样本=1 单针床）
            int needleBed = mainWin.needleBedNum == Global_BTYPE.BTYPE_DNB ? Global_BTYPE.BTYPE_DNB : Global_BTYPE.BTYPE_SNB;
            string jzcModelName = mainWin.machine != null ? mainWin.machine.MachineName : mainWin.machineName;
            // 链块数码序列：梳栉集合（GuideBarsInfo）是宿主类型，封包内核看不到，
            // 故在宿主侧按机型顺序展开成基元集合再传入，筛选口径不变（全收，不过滤 Usage/Show）。
            List<List<int>> jzcCombNumbers = new List<List<int>>();
            var jzcGuideBars = mainWin.machine != null ? mainWin.machine.GuideBars : null;
            if (jzcGuideBars != null)
            {
                foreach (var bar in jzcGuideBars)
                {
                    List<int> nums = RWFile.BuildJzcCombNumbers(bar != null ? bar.CombBasicPath : null, needleBed);
                    if (nums != null && nums.Count > 0)
                        jzcCombNumbers.Add(nums);
                }
            }
            // 封包内核（分区拼装 + 索引回填 + RLE + 头尾 + 落盘）已搬进 ExtraFunc.dll 的 RWFile.MakeJzcFileFromBin；
            // 进度走回调写回 BusyPercent，取值 84/87/89/91/93/95 与搬前逐字相同。
            return RWFile.MakeJzcFileFromBin(path, binBytes, binRows, eachJacWidth, jacBarNum, ptnHeight,
                needleBed, jzcModelName, jzcCombNumbers, percent => Model.FileLoadProgress.BusyPercent = percent);
        }

        //【JZCInfo / ReadJZCFile / MakeBinFromJZCInfo 已随 jzc 解码链一起搬进 ExtraFunc.dll】
        //  JZCInfo 现在是 DLL 的顶层类型（ExtraFunc 的 namespace 同为 WarpKnittingCAD，宿主直接写 JZCInfo 即可），
        //  MakeBinFromJZCInfo 不再读 mainWin，designRowCourse / jacSignalRow 由调用方作为实参传进——
        //  原先的 mainWin == null 守卫换成入参守卫，rowCourse <= 0 仍按 2 解释（口径逐字未动）。
        //  进度：宿主的 BusyPercent = 5 / 12 / 12→20 改走 onProgress 回调，由调用点原值写回 BusyPercent。

        //【链块比对入口也已搬进 ExtraFunc.dll：RWFile.LogJZCCombPathDiff(info, 每把梳栉的 CombBasicPath 列表, 机名)】
        //  展开、比数、两条告警与异常兜底全在 DLL 里；调用点（MainWindow 的 .jzc 分支）只负责取机型梳栉。
        #endregion

        #region MC 读写
        public static MCFile GetMCdata(MCFile mCFile)
        {
            mainWin.productName = mCFile.FileInfo.productName;
            mCFile.FileInfo.machineName = mCFile.FileInfo.machineName.Replace("\r\n", " ").Replace("\n", " ");
            mainWin.machineName = mCFile.FileInfo.machineName;
            mainWin.GetMachine(mainWin.machineName);
            if (mainWin.machine.IsNullOrEmpty())
                return null;
            mainWin.jacBasicPatternInfo = mainWin.GetDefaultTemplate();
            if (mainWin.jacBasicPatternInfo.IsNullOrEmpty()) return null;

            mainWin.horDensity = 16;
            mainWin.verDensity = 18;
            //mainWin.foreNeedle = false;
            mainWin.halfType = false;
            mainWin.eachJacRT_list = new List<int> { 0, 0, 0, 0, 0, 0 };     //Default RT=0

            SetJacOutRow(mainWin.needleBedNum, mainWin.jacBarNum);

            mCFile.JacInfo.jacSize = new List<(int ptnWidth, int ptnHeight)>();
            mCFile.JacInfo.express = new List<(string letter, int repeat)>();
            //mCFile.JacInfo.rowHeight 是 BMPHeight*意匠信号数
            mainWin.totalBmpHeight = mCFile.JacInfo.rowHeight / mainWin.jacSignalRow;
            mainWin.newPtnWidth = (mCFile.JacInfo.rowWidth == 0) ? mCFile.JacInfo.sumOfEachWidth : mCFile.JacInfo.rowWidth;
            mainWin.newPtnHeight = mainWin.PtnHeightOf(mainWin.totalBmpHeight);

            int jac_Num = 0;
            string jac_Item = "";
            //多贾卡文件的纵列是交叉存放的，解码必须按文件口径的总宽进行，后面再反交叉拆成各贾卡
            int mcCrossedWidth = mainWin.newPtnWidth;
            List<int> jacByteDataWidth = new();       //各贾卡花宽字节数

            int jacByteDataLength = 0;      //所有贾卡块 花宽字节数总和

            if (mCFile.JacInfo.jac_dataLength > 0)
            {
                for (int i = 0; i < Global_EXT.DEFNUM_MC; i++)
                {
                    //各块布幅BMP像素宽度，MC_AWIDTH = 0x98/0x99 以A,B,C,D,E,F 顺序记录
                    mainWin.basicWidths[i] = (mCFile.JacInfo.jac_mcData[MCADDR.MC_AWIDTH_H + i * 2] << 8) + mCFile.JacInfo.jac_mcData[MCADDR.MC_AWIDTH_L + i * 2];
                    //MC_NUMSTART = 0xA4;  以A,B,C,D,E,F 顺序记录 拼接次数的起始地址
                    jac_Num = mCFile.JacInfo.jac_mcData[MCADDR.MC_NUMSTART + i * 2];
                    //jac_Item = Convert.ToString(bytes[MCADDR.MC_ITEMSTART + i * 2]);
                    //MC_ITEMSTART = 0xA5; 以A,B,C,D,E,F 顺序记录 拼接块号的起始地址
                    switch (mCFile.JacInfo.jac_mcData[MCADDR.MC_ITEMSTART + i * 2])
                    {
                        case 1:
                            jac_Item = "a";
                            break;
                        case 2:
                            jac_Item = "b";
                            break;
                        case 3:
                            jac_Item = "c";
                            break;
                        case 4:
                            jac_Item = "d";
                            break;
                        case 5:
                            jac_Item = "e";
                            break;
                        case 6:
                            jac_Item = "f";
                            break;
                        default:
                            break;
                    }

                    if (mainWin.basicWidths[i] > 0 && jac_Num > 0 && jac_Item != "")
                    {
                        //获取各贾卡块 花宽字节数
                        if (mainWin.basicWidths[i] % 8 != 0)
                            jacByteDataWidth.Add(mainWin.basicWidths[i] / 8 + 1);
                        else
                            jacByteDataWidth.Add(mainWin.basicWidths[i] / 8);

                        //注意：jacByteDataWidth 只收纳有效块，与循环下标 i 不等长，必须取刚加入的那一项，
                        //否则多块文件（如A无效B有效）时按 i 索引会越界
                        jacByteDataLength += jacByteDataWidth[jacByteDataWidth.Count - 1];

                        mCFile.JacInfo.jacSize.Add((mainWin.basicWidths[i], mainWin.PtnHeightOf(mainWin.totalBmpHeight)));
                        mCFile.JacInfo.express.Add((jac_Item, jac_Num));
                    }
                }
            }

            mainWin.expressList = MainWindow.DeepCopy(mCFile.JacInfo.express);
            // 各贾卡块的花宽/花高同步给主窗口：.mc 打开分支的 UpdatebasicHeights() 依赖 jacSize；
            // 必须在 GetMcJacData 之前拷贝——它返回的是全新的 JacInfo 对象，其中 jacSize 为 null
            mainWin.jacSize = MainWindow.DeepCopy(mCFile.JacInfo.jacSize);
            //传入的是文件口径的交叉总宽，GetMcJacData 按整行解码后只填 colorDatas[0] RWFile
            //【后台化】这段已经是本地纯数据解码：ExtractJacByteDatas / ProcessJacRowData / ProcessJacRowData_1 只读写
            //mCFile 与入参数组，不碰控件、不弹框、不查资源（唯一读主窗口的是 mainWin 上的普通 int 字段，等待期间
            //RunBusy 已把主窗口禁用，取到的是同一份快照）。挪到线程池后，25→45 之间界面不再冻住；
            //AlignMcJacRowData 也一并挪进去（它要 Clone 整块位流，实测几 MB 级）。异常经 RunBusy 原样抛回，
            //仍由本方法与调用方的 catch 接住，弹框依旧在 UI 线程。
            //【进度分层】解码侧只报「整体完成度 0-100」（签名是 BCL 的 Action<int>，以后整族搬进 ExtraFunc.dll 也能编译），
            //本函数之上的 FileLoadProgress 才认识它。26→44 这段区间归本函数换算：该段在 .mc 打开链里
            //正好排在 Pump(25) 与 Pump(45) 之间，全程单调不回跳。
            mCFile.JacInfo = Model.FileLoadProgress.RunBusy(() =>
                //【MC 解码链已整体搬入 ExtraFunc.dll】本地不再留 GetMcJacData / InitializeColorDatas /
                //ExtractJacByteDatas(MCFile) / ProcessJacRowData(MCFile) / ProcessJacRowData_1(8 参)。
                //必须写 RWFile. 限定名（本地定义已删净，裸名会直接编译不过，不可能静默绑到别处）。
                //搬前做了离线逐元素比对：90 组参数 × 256,638 个 (color,jacOffset) 全等，另 18 组除零守卫两侧同抛。
                RWFile.GetMcJacData(mCFile, mainWin.jacBarNum, mainWin.jacOutRow, mainWin.basicWidths, jacByteDataWidth, AlignMcJacRowData(mCFile),
                    percent => Model.FileLoadProgress.BusyPercent = 26 + (18 * percent) / 100));
            //多贾卡文件的纵列是按列交错的，这里反交叉成每把贾卡一张图，并把花宽收敛为单贾卡口径
            SplitMcCrossedJacData(mCFile, mcCrossedWidth);
            mCFile.CombInfo = RWFile.GetMcCombData();      //花梳待完善

            return mCFile;
        }

        /// <summary>
        /// MC 每行记录的真实布局是 [comb_dataLength 字节的梳栉/垫纱偏移字段][jac_dataLength 字节贾卡位流][余量]，
        /// 记录长度即 dataLength（头部 MC_HYDATALEN/MC_ALLDATALEN 与 MC_DATASTART 三个字段可直接对上：
        /// 数据区起点 + 行数×记录长 + 版权尾块 = 文件长度）。但 RWFile.GetMcJacData 是从记录开头直接取
        /// jac_dataLength 字节当贾卡位流解码的，于是每行最左边 comb_dataLength×8 列被那几字节字段占据
        /// （表现为花型左端一条几乎全空的窄带），行尾等量的真实贾卡列则被挤掉。
        /// 这里在交给 DLL 之前把每条记录的贾卡段前移到记录开头，使解码对齐；不改动 jac_mcData 本身，
        /// 梳栉数据仍由 GetMcCombData 按原布局读取。仅当每行行首那几字节确实像偏移字段（值都很小、
        /// 不像随机位流）时才前移，避免误伤其它布局的 MC 文件。
        /// </summary>
        /// <param name="mCFile">已执行完 ReadMCFile 的 MC 文件对象</param>
        /// <returns>对齐后的贾卡数据；不需对齐时返回原始数组</returns>
        private static byte[] AlignMcJacRowData(MCFile mCFile)
        {
            byte[] raw = mCFile.JacInfo.jac_mcData;
            int recLen = mCFile.JacInfo.dataLength;           //每行记录总长
            int combLen = mCFile.JacInfo.comb_dataLength;     //每行行首梳栉/偏移字段长
            int jacBytes = mCFile.JacInfo.jac_dataLength;     //每行贾卡位流字节数
            int rows = mCFile.JacInfo.rowHeight;              //BMP 横列数
            int dataStart = (int)MCADDR.MC_DATASTART;         //数据区起始偏移（头部显式记录）

            if (raw == null || combLen <= 0 || jacBytes <= 0 || rows <= 0 || recLen < combLen + jacBytes)
                return raw;
            if (dataStart < 0 || dataStart + (long)rows * recLen > raw.Length)
                return raw;

            //特征校验：行首字段应为小值（垫纱/偏移量），若与后面的位流一样接近随机则不做前移
            for (int y = 0; y < rows; y++)
            {
                int rec = dataStart + y * recLen;
                for (int k = 0; k < combLen; k++)
                {
                    if (raw[rec + k] >= 0x20)
                        return raw;
                }
            }

            byte[] aligned = (byte[])raw.Clone();
            for (int y = 0; y < rows; y++)
            {
                int rec = dataStart + y * recLen;
                Buffer.BlockCopy(raw, rec + combLen, aligned, rec, jacBytes);
            }
            return aligned;
        }

        /// <summary>
        /// MC 多贾卡反交叉。文件里各把贾卡的纵列按列交错存放（导出口径见 GetJac16radix 的
        /// #region 交叉处理：逐行以单贾卡列号 wid 依次排放 jac0、jac1… 同一列的值），
        /// 而 RWFile.GetMcJacData 只把整行交错数据填进 colorDatas[0]（花宽 = 单贾卡花宽 × jacBarNum），
        /// 其余贾卡是空表，因此双贾卡文件打开后只有贾卡1 且图上两把贾卡的数据交叉。
        /// 这里按同样的交错关系把它拆成 jacBarNum 张单贾卡数据，并把 basicWidths/jacSize/newPtnWidth
        /// 换成单贾卡花宽（与 .bin/.kmo 分支的 rowWidth / JacBarNum 口径一致），供贾卡1、贾卡2各自成图。
        /// 顺带完成横列反序：机器文件的记录是自下而上存放的（导出侧三处“从下往上，逐行扫描”为证，
        /// .bin 的参考解码也是用 InsertRange(0,…) 把每解出的一组横列插到最前面），而 GetMcJacData 不做
        /// 这件事，所以这里按倒序输出行，使 colorDatas 的行0 = 最上横列，与 .bin/.kmo 分支口径统一，
        /// UI 层就不需要再 compose→FlipImage→split 做一次显示层的垂直翻转（那种写法只覆盖当前
        /// seleJacIndex，切到贾卡2 仍是上下颠倒的）。
        /// </summary>
        /// <param name="mCFile">已执行完 GetMcJacData 的 MC 文件对象</param>
        /// <param name="crossedWidth">文件纵列总数（各把贾卡交叉后的总花宽）</param>
        private static void SplitMcCrossedJacData(MCFile mCFile, int crossedWidth)
        {
            int jacBarNum = mainWin.jacBarNum;
            if (jacBarNum <= 1 || crossedWidth <= 0 || crossedWidth % jacBarNum != 0)
                return;

            var colorDatas = mCFile.JacInfo.colorDatas;
            if (colorDatas == null || colorDatas.Length < jacBarNum ||
                colorDatas[0] == null || colorDatas[0].Count == 0)
                return;

            //只有其余贾卡都没数据时才需要应用层拆，避免 GetMcJacData 已拆好时重复拆
            for (int jacIndex = 1; jacIndex < jacBarNum; jacIndex++)
            {
                if (colorDatas[jacIndex] != null && colorDatas[jacIndex].Count > 0)
                    return;
            }

            int perWidth = crossedWidth / jacBarNum;        //单贾卡花宽
            for (int block = 0; block < colorDatas[0].Count; block++)
            {
                var src = colorDatas[0][block];
                if (src == null || src.Count == 0 || src.Count % crossedWidth != 0)
                    continue;                               //不是整行对齐的数据，不拆以免错位

                int rowCount = src.Count / crossedWidth;    //BMP 横列数
                for (int jacIndex = 0; jacIndex < jacBarNum; jacIndex++)
                {
                    var oneJac = new List<(int, int)>(perWidth * rowCount);
                    //自下而上倒序取行，等价于整图垂直翻转（(色号,垫纱偏移)成对搬运，不靠颜色反查）
                    for (int y = rowCount - 1; y >= 0; y--)
                    {
                        int col = y * crossedWidth + jacIndex;      //该贾卡占的列奇偶由 jacIndex 决定
                        for (int x = 0; x < perWidth; x++, col += jacBarNum)
                        {
                            var cell = src[col];
                            oneJac.Add((cell.Item1, cell.Item2));
                        }
                    }

                    if (jacIndex == 0)
                        colorDatas[0][block] = oneJac;
                    else
                    {
                        if (colorDatas[jacIndex] == null)
                            colorDatas[jacIndex] = new List<List<(int, int)>>();
                        if (colorDatas[jacIndex].Count > block)
                            colorDatas[jacIndex][block] = oneJac;
                        else
                            colorDatas[jacIndex].Add(oneJac);
                    }
                }
            }

            //尺寸按单贾卡口径收敛（jacSize 已在上边拷给 mainWin，GetMcJacData 返回的对象里它是 null）
            for (int i = 0; i < Global_EXT.DEFNUM_MC; i++)
            {
                if (mainWin.basicWidths[i] > 0)
                    mainWin.basicWidths[i] /= jacBarNum;
            }
            for (int i = 0; i < mainWin.jacSize.Count; i++)
            {
                mainWin.jacSize[i] = (mainWin.jacSize[i].ptnWidth / jacBarNum, mainWin.jacSize[i].ptnHeight);
            }
            mainWin.newPtnWidth = perWidth;
        }
        #endregion

        #region KMO数据读取
        /// <summary>
        /// 读取 KMO 花型文件到 mainWin（安全加固：入口 try/catch + 外部输入验证 + 数组上界钳位 + 控制字符清洗）
        /// </summary>
        public static KMOJacFile GetKMOJacFile(KMOJacFile kmoJacFile)
        {
            try
            {
                // === P0 结构性前置校验（拒绝外部恶意/损坏文件） ===
                if (kmoJacFile?.FileInfo == null || kmoJacFile.JacExt == null || kmoJacFile.JacInfo == null) return null;
                if (mainWin == null || mainWin.basicWidths == null || mainWin.basicHeights == null) return null;
                // numOfExtend 限制到目标数组上界（mainWin.basicWidths.Length 固定 6），防 IndexOutOfRange
                if (kmoJacFile.JacExt.numOfExtend < 0 || kmoJacFile.JacExt.numOfExtend > mainWin.basicWidths.Length) return null;
                // 防下游 OOM/卡死：rowHeight 与 expressList 长度上限
                if (kmoJacFile.JacInfo.rowHeight <= 0 || kmoJacFile.JacInfo.rowHeight > 100000) return null;
                if ((kmoJacFile.JacExt.expressList?.Length ?? 0) > 4096) return null;
                // JacExt.basicWidths 列表不能为 null（后面要按索引读）
                if (kmoJacFile.JacExt.basicWidths == null) return null;

                mainWin.file_version = kmoJacFile.FileInfo.formatVersion?.ToString() ?? "";
                mainWin.productName = SanitizeXmlText(kmoJacFile.FileInfo.productName);
                if (string.IsNullOrEmpty(mainWin.machineName))     //旧写法 == string.Empty 会漏 null 情形
                {
                    mainWin.machineName = SanitizeXmlText(kmoJacFile.FileInfo.machineName);
                    mainWin.GetMachine(mainWin.machineName);
                }
                mainWin.machineGauge = "E" + (kmoJacFile.FileInfo.feinheit ?? "");
                if (mainWin.machine.IsNullOrEmpty())
                    return null;
                //mainWin.jacBasicPatternInfo = mainWin.GetDefaultTemplate();   //读取kmo_el文件时已初始化，应该以el数据为准
                if (mainWin.jacBasicPatternInfo.IsNullOrEmpty())
                    return null;
                mainWin.horDensity = 16;
                mainWin.verDensity = 18;
                mainWin.halfType = false;
                mainWin.jacBarNum = mainWin.machine.JacBarNum;

                // === P0 除零前置：jacBarNum 参与取模、jacOutRow 参与除法 ===
                if (mainWin.jacBarNum <= 0 || mainWin.jacOutRow <= 0)
                    return null;

                mainWin.totalBmpHeight = kmoJacFile.JacInfo.rowHeight / mainWin.jacSignalRow;
                mainWin.newPtnHeight = mainWin.PtnHeightOf(mainWin.totalBmpHeight);
                for (int i = 0; i < kmoJacFile.JacExt.numOfExtend; i++)
                {
                    if (i >= kmoJacFile.JacExt.basicWidths.Count)
                    {
                        // 工艺文件有错：声明的横向分循环段数多于实际宽度段数（实测 Catonic__11AA.kmo 声明 4 段、只有 1 段）。
                        // 试过按实际段数钳位放行，但 ExtraFunc.dll 的 RWFile.GetKMOJacData 内部有同一处假设、照样按声明段数
                        // 索引而抛 ArgumentOutOfRangeException，colorDatas 因此为空，下游 GetJacBasicPatternInfo 再抛
                        // ArgumentNullException，用户只剩一句无信息量的“文件导入失败”。故仍在弹框处早退，只把原因说清楚。
                        // 另注：该文件自身并不矛盾 —— JACQUARDMASCHINENMATRIX 写着 anzahlBarren=1/anzahlMatrizen=1、
                        // data 长 756×294 正好覆盖全机宽 4536，是读取侧把 @AnzahlTeilRapporte（机器横向分循环数）当成了段数；
                        // 要真正支持，得先定“整幅 1 块 4536 还是 4 块×1134”的工艺口径，再解决 DLL 内部按声明段数取数。
                        MessageBox.Show(string.Format((string)Application.Current.FindResource("KmoRapportCountMismatch"),
                                kmoJacFile.JacExt.numOfExtend, kmoJacFile.JacExt.basicWidths.Count),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return null;
                    }
                    if (kmoJacFile.JacExt.basicWidths[i] % mainWin.jacBarNum != 0)
                    {
                        // 当前工艺非双2/3贾卡工艺
                        MessageBox.Show((string)Application.Current.FindResource("TheCurrentProcessIsNot") + mainWin.jacBarNum +
                            (string)Application.Current.FindResource("JacProcess"), (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return null;
                    }
                    else
                    {
                        mainWin.basicWidths[i] = kmoJacFile.JacExt.basicWidths[i] / mainWin.jacBarNum;
                        mainWin.basicHeights[i] = mainWin.totalBmpHeight;
                    }
                }
                mainWin.newPtnWidth = mainWin.basicWidths[0];
                mainWin.expressList = MainWindow.DeepCopy(CustomConverter.StringToExpress(kmoJacFile.JacExt.expressList));

                RWFile.GetKMOJacData(kmoJacFile, mainWin.jacBarNum, kmoJacFile.JacExt.basicWidths, mainWin.totalBmpHeight, mainWin.jacSignalRow);
                return kmoJacFile;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Get Jac File parse failed");
                return null;
            }
        }
        /// <summary>
        /// 读取 KMO EL 文件到 mainWin（安全加固：同 Jac 版模式 + 补全旧版缺失的源侧 basicWidths.Count 上界检查）
        /// </summary>
        public static KMOELFile GetKMOELFile(KMOELFile kmoELFile)
        {
            try
            {
                // === P0 结构性前置校验 ===
                if (kmoELFile?.FileInfo == null || kmoELFile.ELExt == null) return null;
                if (mainWin == null || mainWin.basicWidths == null || mainWin.basicHeights == null) return null;
                if (kmoELFile.ELExt.basicWidths == null) return null;
                // numOfExtend 限制到目标数组上界（mainWin.basicWidths.Length 固定 6），防 IndexOutOfRange
                if (kmoELFile.ELExt.numOfExtend < 0 || kmoELFile.ELExt.numOfExtend > mainWin.basicWidths.Length) return null;
                // 防下游 OOM：machineRowHeight 与 expressList 长度上限
                if (kmoELFile.FileInfo.elRowHeight < 0 || kmoELFile.FileInfo.elRowHeight > 200000) return null;
                if ((kmoELFile.ELExt.expressList?.Length ?? 0) > 4096) return null;

                mainWin.file_version = kmoELFile.FileInfo.formatVersion?.ToString() ?? "";
                mainWin.productName = SanitizeXmlText(kmoELFile.FileInfo.productName);
                mainWin.machineName = SanitizeXmlText(kmoELFile.FileInfo.machineName);
                mainWin.machineGauge = "E" + (kmoELFile.FileInfo.feinheit ?? "");
                mainWin.GetMachine(mainWin.machineName);
                if (mainWin.machine.IsNullOrEmpty())
                    return null;
                mainWin.jacBasicPatternInfo = mainWin.GetDefaultTemplate();
                if (mainWin.jacBasicPatternInfo.IsNullOrEmpty())
                    return null;
                mainWin.horDensity = 16;
                mainWin.verDensity = 18;
                mainWin.halfType = false;
                mainWin.needleBedNum = mainWin.machine.NeedleBedNum;
                mainWin.jacBarNum = mainWin.machine.JacBarNum;
                // 档位必须先于取模板确定：GetDefaultTemplate()（MainWindow L12020-12027）纯按 selectedLayoutType
                // 取模板，而 selectedLayoutType 只由下面的 SetJacOutRow 按机型赋值/回写。原先的顺序是「先取模板、
                // 后定档位」，新进程里 selectedLayoutType 缺省 0 ⇒ 开 2*4 机型的 .kmo 会取到 1*2 模板（链块串为空），
                // 而 OffCode 按 jacOutRow=8 需要 4 段链块 ⇒ 基本组织页 DowithCombString L1961 的
                // partDictionary[i/2] 越界抛 KeyNotFoundException，页面初始化就地中断（2026-11-25 实测，
                // 见 specs/DesignRowCourse-Design.md §10 第 7 条）。其余三条开档路径都是先定档位再取模板。
                SetJacOutRow(mainWin.needleBedNum, mainWin.jacBarNum);
                // 保持改动前的末态：原顺序里 SetJacOutRow 是在模板取好之后回写该字段的（L2384-2385），
                // 对调后模板行自带的值未必等于本次档位，这里显式补齐，下游按此字段取档位的代码不受影响。
                mainWin.jacBasicPatternInfo.SelectedLayoutType = (int)mainWin.selectedLayoutType;
                if (kmoELFile.ELExt.numOfExtend == 0 || mainWin.jacOutRow == 0)
                {
                    // 工艺文件有错
                    MessageBox.Show((String)Application.Current.FindResource("InvalidFileFormat"),
                        (string)Application.Current.FindResource("Error"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return null;
                }

                mainWin.newPtnHeight = kmoELFile.FileInfo.elRowHeight / mainWin.needleBedNum;
                mainWin.totalBmpHeight = mainWin.BmpRowsOf(mainWin.newPtnHeight);

                for (int i = 0; i < kmoELFile.ELExt.numOfExtend; i++)
                {
                    // === P0 旧版缺失：源侧列表上界检查（Jac 版已有，EL 版没有，恶意文件可造成 IndexOutOfRange）===
                    if (i >= kmoELFile.ELExt.basicWidths.Count)
                    {
                        // 与 Jac 段同一处矛盾（声明的段数多于实际宽度段数），文案同口径，钳位放行的后果见 Jac 段注释
                        MessageBox.Show(string.Format((string)Application.Current.FindResource("KmoRapportCountMismatch"),
                                kmoELFile.ELExt.numOfExtend, kmoELFile.ELExt.basicWidths.Count),
                            (string)Application.Current.FindResource("Error"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return null;
                    }
                    mainWin.basicWidths[i] = kmoELFile.ELExt.basicWidths[i];
                    mainWin.basicHeights[i] = mainWin.totalBmpHeight;
                }
                mainWin.newPtnWidth = mainWin.basicWidths[0];
                mainWin.expressList = MainWindow.DeepCopy(CustomConverter.StringToExpress(kmoELFile.ELExt.expressList));

                if (mainWin.newPtnWidth == 0 || mainWin.newPtnHeight == 0)
                {
                    // 工艺文件有错
                    MessageBox.Show((String)Application.Current.FindResource("InvalidFileFormat"),
                        (string)Application.Current.FindResource("Error"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return null;
                }

                return kmoELFile;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Get EL File parse failed");
                return null;
            }
        }
        #endregion
        public static void SetJacOutRow(int needleNum, int jacBarNum)
        {
            switch (needleNum)      //针床类型
            {
                case Global_BTYPE.BTYPE_SNB:     //单针床
                    // 单针床的 1*2 / 1*4 由 OpenFile 选框（btnOK_Click）按用户「意匠信息」下拉的显式选择定，
                    // 本方法在 GetMachine 之后调用，选框已把 jacFabricInfo/jacOutRow/selectedLayoutType 落好值。
                    // 旧写法只按机名里有没有 "RJPC" 硬判，RSJ6/2 这类单针床机型在选框里选 1*4 会被盖回 1*2
                    //（2026-12-09 实测）。这里改为优先尊重选框结果，仅当选框没给出单针床档位（其它调用链/异常）
                    // 时才回退到机名启发式。
                    if (mainWin.jacFabricInfo == "1*2")
                    {
                        mainWin.jacOutRow = 2;
                        mainWin.selectedLayoutType = LayoutType.OneByTwo;
                    }
                    else if (mainWin.jacFabricInfo == "1*4")
                    {
                        mainWin.jacOutRow = 4;
                        mainWin.selectedLayoutType = LayoutType.OneByFour;
                    }
                    else if (mainWin.machineName.Contains("RJPC"))     //兜底：无选框结果时按机名
                    {
                        mainWin.jacFabricInfo = "1*4";
                        mainWin.jacOutRow = 4;
                        mainWin.selectedLayoutType = LayoutType.OneByFour;
                    }
                    else
                    {
                        mainWin.jacFabricInfo = "1*2";
                        mainWin.jacOutRow = 2;
                        mainWin.selectedLayoutType = LayoutType.OneByTwo;
                    }
                    break;

                case Global_BTYPE.BTYPE_DNB:     //双针床
                    // 与单针床同源：2*2 / 2*4 由 OpenFile 选框（btnOK_Click）按用户「意匠信息」下拉的显式选择定，
                    // 本方法在 GetMachine 之后调用，选框已把 jacFabricInfo/jacOutRow/selectedLayoutType 落好值。
                    // 旧写法只按 jacBarNum 硬判（>0 一律 2*4），RDPJ7/3 这类机型在选框里选 2*2 会被盖回 2*4
                    //（2026-12-09 实测）。这里改为优先尊重选框结果，仅当选框没给出双针床档位（其它调用链/异常）
                    // 时才回退到把数启发式。
                    if (mainWin.jacFabricInfo == "2*2")
                    {
                        mainWin.jacOutRow = 4;
                        mainWin.selectedLayoutType = LayoutType.TwoByTwo;
                    }
                    else if (mainWin.jacFabricInfo == "2*4")
                    {
                        mainWin.jacOutRow = 8;
                        mainWin.selectedLayoutType = LayoutType.TwoByFour;
                    }
                    else if (jacBarNum == 0)     //兜底：无选框结果时按把数（贾卡数为0   双针床无贾卡）
                    {
                        mainWin.jacFabricInfo = "2*2";
                        mainWin.jacOutRow = 4;
                        mainWin.selectedLayoutType = LayoutType.TwoByTwo;
                    }
                    else                          //兜底：贾卡数为1/2/3 双针床单/双/三贾卡
                    {
                        mainWin.jacFabricInfo = "2*4";
                        mainWin.jacOutRow = 8;
                        mainWin.selectedLayoutType = LayoutType.TwoByFour;
                    }
                    break;
            }
            if (mainWin.jacBasicPatternInfo != null)
                mainWin.jacBasicPatternInfo.SelectedLayoutType = (int)mainWin.selectedLayoutType;
        }

        #region xml文件
        /// <summary>
        /// 保存贾卡花型数据到XML文件（含安全加固：前置校验、快照隔离、控制字符清理、异常兜底）
        /// </summary>
        public static bool SaveXMLJacFile(string xmlPath, KMOJacFile kmoJacFile, int jac_RT)
        {
            try
            {
                // === P0 前置校验 ===
                if (string.IsNullOrEmpty(xmlPath)) return false;
                if (kmoJacFile == null) return false;
                if (mainWin == null) return false;
                if (mainWin.basicWidths == null) return false;
                if (mainWin.expressList == null) return false;
                if (mainWin.jacOutRow <= 0) return false;
                if (mainWin.jacBasicPatternInfo == null) return false;
                if (mainWin.colorDatas == null) return false;

                // === P1 一次性快照，消除跨线程竞态 ===
                string snapProductName = mainWin.productName ?? "";
                string snapMachineName = mainWin.machineName ?? "";
                string snapMachineGauge = mainWin.machineGauge ?? "";
                int[] snapBasicWidths = (int[])mainWin.basicWidths.Clone();
                var snapExpressList = MainWindow.DeepCopy(mainWin.expressList);
                int snapJacBarNum = mainWin.jacBarNum;
                //【F=1 折算】贾卡横列数与 .zk 链同口径取 jacSignalRow（OffCode 串长也是它）：
                //读侧 L1387 本来就是用 rowHeight / jacSignalRow 反推 totalBmpHeight，写侧再用基准 jacOutRow
                //会让 F=1 读回花高翻倍，而 GetBytesListFromStrOffCode 按 jacOutRow 取字符时还会越过短串尾、
                //在 DLL 里 catch 后弹「错误／索引超出了数组边界」（与 .zk 链同源）。F=2 时两值恒等，逐位不变。
                int snapExportJacRow = mainWin.jacSignalRow;
                int snapTotalBmpHeight = mainWin.totalBmpHeight;
                int snapFullWidth = mainWin.fullWidth;                                //门幅(英寸)
                var snapColorDatas = mainWin.colorDatas;                              //引用传递，下游 GetJac16radix 内部自己拷贝
                var snapOrgCode = mainWin.jacBasicPatternInfo.OrgCode;
                bool snapOddEvenFlag = mainWin.oddEvenIndependentFlag;
                bool snapRTbyColorFlag = mainWin.RTbyColorFlag;
                var snapEachJacRTList = mainWin.eachJacRT_list;

                // === P0 DateTime 直接用 Now，不再 ToString→ParseExact（避免非中文 locale FormatException）===
                DateTime dateTime = DateTime.Now;
                string outputDateStr = dateTime.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
                // 正则提取所有数字（已加 null 保护 via snap）
                string strGauge = Regex.Replace(snapMachineGauge, "[^0-9]", "");

                // P3: 版本号一次反射取到 + 只保 major.minor
                var asmVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                string versionStr = asmVer != null ? $"{asmVer.Major}.{asmVer.Minor}" : "1.0";

                kmoJacFile.FileInfo = new KMO_FileInfo()
                {
                    productName = SanitizeXmlText(snapProductName),
                    machineName = SanitizeXmlText(snapMachineName),
                    musterDatum = outputDateStr,
                    feinheit = strGauge,
                    providerSoftware = "ZKCAD " + versionStr,
                    mc_breite_zoll = snapFullWidth,                 //门幅(英寸)，来自幅宽扩展窗口
                    provider = "ZAYKA",
                    provided_on = outputDateStr,
                };

                
                #region  贾卡工艺数据
                int eachJacWidth = 0;
                //获取单个贾卡的扩展花宽eachJacWidth
                foreach (var expressData in snapExpressList)
                {
                    int imageIndex = CustomConverter.LetterToInt(expressData.letter) - 1;
                    // 防御性检查：下界 + 上界（旧版仅防 <0，公式含字母 G+ 时会 IndexOutOfRange）
                    if (imageIndex < 0 || imageIndex >= snapBasicWidths.Length)
                        continue;
                    eachJacWidth += snapBasicWidths[imageIndex] * expressData.repeat;
                }
                if (mainWin.ExtendedCanvasButton.IsChecked == true)
                {
                    kmoJacFile.JacExt = new KMO_JacExt()
                    {
                        expressList = "a*1",
                        basicWidths = new List<int> { eachJacWidth },
                        hauptrapport = -1
                    };
                }
                else
                {
                    kmoJacFile.JacExt = new KMO_JacExt()
                    {

                        expressList = MainWindow.DeepCopy(CustomConverter.ExpressToString(snapExpressList)),
                        //关注双贾卡文件导出时，basicWidths应该*2
                        basicWidths = snapBasicWidths.ToList(),
                        hauptrapport = -1
                    };
                }
                //记录单个贾卡的不同block花宽和
                int sumofEachJac = 0;
                foreach (var basicWidth in snapBasicWidths)
                {
                    if (basicWidth <= 0)
                        continue;
                    sumofEachJac += basicWidth;
                }
                //获取多个贾卡的总花宽
                int sumofRowWidth = sumofEachJac * snapJacBarNum;
                if (mainWin.ExtendedCanvasButton.IsChecked == true)
                {
                    sumofRowWidth = eachJacWidth * snapJacBarNum;
                }
                int rowHeight = snapTotalBmpHeight * snapExportJacRow;
                // [KMO行距一致性] zeilenlaenge 必须 == GetJac16radix 实际每行吐出的字节数(按总花宽连续打包 = ceil(sumofRowWidth/8))，
                // 而非旧写法"各块各自补齐到字节再求和"。后者在多块且(块宽×贾卡数)非8倍数时 > 真实行距
                // (例：4块各245×2贾卡→每块62字节共248，而数据行距实为 ceil(1960/8)=245)，
                // 织机按 zeilenlaenge 逐行取数会缺 (248-245)×1856=5568 字节而解析失败(导出的.kmo打不开)。
                // 单块、或每块(宽度×贾卡数)能被8整除时两种算法恒等，故对既有能正常打开的花型零回归。
                int jacByteDataWidth = (sumofRowWidth + 7) / 8;

                byte[] JacData = GetJac16radix(sumofRowWidth, rowHeight, snapExportJacRow, snapJacBarNum,
                    snapBasicWidths, snapColorDatas, snapOddEvenFlag, snapOrgCode,
                    snapRTbyColorFlag, snapEachJacRTList);
                string base64Str = Convert.ToBase64String(JacData);
                if (mainWin.ExtendedCanvasButton.IsChecked == true)
                {
                    kmoJacFile.JacInfo = new KMO_JacInfo()
                    {
                        sumOfEachWidth = eachJacWidth * snapJacBarNum,
                        rowHeight = snapTotalBmpHeight * snapExportJacRow,
                        zeilenlaenge = jacByteDataWidth,        //贾卡花宽字节数
                        anzahlBarren = 1,                       //Barren数量 未知
                        RT = jac_RT,                            //贾卡梳的RT
                        anzahlGrundnadeln = 1,                  //Grundnadeln数量 未知
                        encoding = "BASE64",
                        data = base64Str
                    };
                }
                else
                {
                    kmoJacFile.JacInfo = new KMO_JacInfo()
                    {
                        sumOfEachWidth = sumofEachJac * snapJacBarNum,
                        rowHeight = snapTotalBmpHeight * snapExportJacRow,
                        zeilenlaenge = jacByteDataWidth,        //贾卡花宽字节数
                        anzahlBarren = 1,                       //Barren数量 未知
                        RT = jac_RT,                            //贾卡梳的RT
                        anzahlGrundnadeln = 1,                  //Grundnadeln数量 未知
                        encoding = "BASE64",
                        data = base64Str
                    };
                }
                    
                #endregion

                XmlDocument document = new XmlDocument();
                // 2. 创建根节点 PROCADJACQUARDMUSTER
                XmlElement rootNode = document.CreateElement("PROCADJACQUARDMUSTER");
                // 文件头属性（P3：复用入口已取过的 versionStr，不再反射）
                Version version = new Version(versionStr);
                // 参数 2 表示只返回 major.minor 格式
                rootNode.SetAttribute("formatVersion", version.ToString(2));
                rootNode.SetAttribute("musterName", kmoJacFile.FileInfo.productName ?? "");
                rootNode.SetAttribute("maschinenName", kmoJacFile.FileInfo.machineName ?? "");
                rootNode.SetAttribute("musterDatum", kmoJacFile.FileInfo.musterDatum ?? "");
                rootNode.SetAttribute("feinheit", kmoJacFile.FileInfo.feinheit?.ToString() ?? "");             //machine guage
                rootNode.SetAttribute("Provider", kmoJacFile.FileInfo.provider ?? "");
                rootNode.SetAttribute("Provided_on", kmoJacFile.FileInfo.provided_on ?? "");
                rootNode.SetAttribute("ProviderSoftware", kmoJacFile.FileInfo.providerSoftware ?? "");
                rootNode.SetAttribute("mc_breite_zoll", kmoJacFile.FileInfo.mc_breite_zoll.ToString());         //门幅
                document.AppendChild(rootNode);
                // 3. 创建幅宽扩展节点 BREITENAUFBAU
                // 优化：使用 RemoveAll 安全地移除所有为 0 的宽度，避免在循环中修改集合导致索引错乱
                kmoJacFile.JacExt.basicWidths.RemoveAll(w => w == 0);
                XmlElement widthNode = document.CreateElement("BREITENAUFBAU");
                //for (int i = kmoJacFile.JacExt.basicWidths.Count - 1; i >= 0; i--)
                //{
                //    if (kmoJacFile.JacExt.basicWidths[i] == 0)
                //    {
                //        kmoJacFile.JacExt.basicWidths.RemoveAt(i);
                //    }
                //}
                // 添加各分块宽度
                if (mainWin.ExtendedCanvasButton.IsChecked == true)
                {
                    XmlElement teilNode = document.CreateElement("TEILRAPPORT");
                    teilNode.SetAttribute("breite", (eachJacWidth * snapJacBarNum).ToString());
                    widthNode.AppendChild(teilNode);
                    
                }
                else
                {
                    foreach (int w in kmoJacFile.JacExt.basicWidths)
                    {
                        XmlElement teilNode = document.CreateElement("TEILRAPPORT");
                        teilNode.SetAttribute("breite", (w * snapJacBarNum).ToString());
                        widthNode.AppendChild(teilNode);
                    }
                }
                rootNode.AppendChild(widthNode);

                if (mainWin.ExtendedCanvasButton.IsChecked == true)
                {
                    kmoJacFile.JacExt.numOfExtend = 1;
                    widthNode.SetAttribute("AnzahlTeilRapporte", kmoJacFile.JacExt.numOfExtend.ToString());     //不同贾卡block的数量
                    widthNode.SetAttribute("Formel", SanitizeXmlText(kmoJacFile.JacExt.expressList ?? ""));                      //扩展公式
                    widthNode.SetAttribute("Hauptrapport", kmoJacFile.JacExt.hauptrapport.ToString() ?? "");    //"主报告" 待用
                                                                                                                // 4. 创建主体贾卡a的高度扩展节点
                    XmlElement heightNode = document.CreateElement("LAENGENAUFBAU");
                    heightNode.SetAttribute("AnzahlTeilRapporte", "1");                                         //主体贾卡的数量
                    heightNode.SetAttribute("Formel", "a");                                                     //主体贾卡a

                    XmlElement teilHeightNode = document.CreateElement("TEILRAPPORT");
                    teilHeightNode.SetAttribute("laenge", kmoJacFile.JacInfo.rowHeight.ToString() ?? "0");      //工艺花高
                    heightNode.AppendChild(teilHeightNode);
                    rootNode.AppendChild(heightNode);

                    XmlElement JACQUARDMATRIZENNode = document.CreateElement("JACQUARDMATRIZEN");
                    JACQUARDMATRIZENNode.SetAttribute("anzahlMatrizen", "1");                                   //矩阵数量，表示有data
                                                                                                                // 5. 创建贾卡矩阵信息节点
                    XmlElement matrixNode = document.CreateElement("JACQUARDMASCHINENMATRIX");
                    matrixNode.SetAttribute("breite", kmoJacFile.JacInfo.sumOfEachWidth.ToString());            //不同贾卡block的花宽和
                    matrixNode.SetAttribute("laenge", kmoJacFile.JacInfo.rowHeight.ToString());                 //工艺花高
                    matrixNode.SetAttribute("zeilenlaenge", kmoJacFile.JacInfo.zeilenlaenge.ToString());        //贾卡花宽字节数
                    matrixNode.SetAttribute("anzahlBarren", kmoJacFile.JacInfo.anzahlBarren.ToString());        //Barren数量 未知
                    matrixNode.SetAttribute("RT", kmoJacFile.JacInfo.RT.ToString());                            //RT值
                    matrixNode.SetAttribute("anzahlGrundnadeln", kmoJacFile.JacInfo.anzahlGrundnadeln.ToString());  //Grundnadeln数量 未知
                    matrixNode.SetAttribute("encoding", kmoJacFile.JacInfo.encoding ?? "");
                    // 注意：写入时需要确保 data 字段是有效的 Base64 字符串
                    // 如果内存中是 byte[]，需转换: Convert.ToBase64String(bytes)
                    matrixNode.SetAttribute("data", kmoJacFile.JacInfo.data ?? "");

                    JACQUARDMATRIZENNode.AppendChild(matrixNode);
                    rootNode.AppendChild(JACQUARDMATRIZENNode);
                }
                else
                {
                    kmoJacFile.JacExt.numOfExtend = kmoJacFile.JacExt.basicWidths.Count;
                    widthNode.SetAttribute("AnzahlTeilRapporte", kmoJacFile.JacExt.numOfExtend.ToString());     //不同贾卡block的数量
                    widthNode.SetAttribute("Formel", SanitizeXmlText(kmoJacFile.JacExt.expressList ?? ""));                      //扩展公式
                    widthNode.SetAttribute("Hauptrapport", kmoJacFile.JacExt.hauptrapport.ToString() ?? "");    //"主报告" 待用
                                                                                                                // 4. 创建主体贾卡a的高度扩展节点
                    XmlElement heightNode = document.CreateElement("LAENGENAUFBAU");
                    heightNode.SetAttribute("AnzahlTeilRapporte", "1");                                         //主体贾卡的数量
                    heightNode.SetAttribute("Formel", "a");                                                     //主体贾卡a

                    XmlElement teilHeightNode = document.CreateElement("TEILRAPPORT");
                    teilHeightNode.SetAttribute("laenge", kmoJacFile.JacInfo.rowHeight.ToString() ?? "0");      //工艺花高
                    heightNode.AppendChild(teilHeightNode);
                    rootNode.AppendChild(heightNode);

                    XmlElement JACQUARDMATRIZENNode = document.CreateElement("JACQUARDMATRIZEN");
                    JACQUARDMATRIZENNode.SetAttribute("anzahlMatrizen", "1");                                   //矩阵数量，表示有data
                                                                                                                // 5. 创建贾卡矩阵信息节点
                    XmlElement matrixNode = document.CreateElement("JACQUARDMASCHINENMATRIX");
                    matrixNode.SetAttribute("breite", (kmoJacFile.JacInfo.sumOfEachWidth / snapJacBarNum).ToString());            //不同贾卡block的花宽和
                    matrixNode.SetAttribute("laenge", kmoJacFile.JacInfo.rowHeight.ToString());                 //工艺花高
                    matrixNode.SetAttribute("zeilenlaenge", kmoJacFile.JacInfo.zeilenlaenge.ToString());        //贾卡花宽字节数
                    matrixNode.SetAttribute("anzahlBarren", kmoJacFile.JacInfo.anzahlBarren.ToString());        //Barren数量 未知
                    matrixNode.SetAttribute("RT", kmoJacFile.JacInfo.RT.ToString());                            //RT值
                    matrixNode.SetAttribute("anzahlGrundnadeln", kmoJacFile.JacInfo.anzahlGrundnadeln.ToString());  //Grundnadeln数量 未知
                    matrixNode.SetAttribute("encoding", kmoJacFile.JacInfo.encoding ?? "");
                    // 注意：写入时需要确保 data 字段是有效的 Base64 字符串
                    // 如果内存中是 byte[]，需转换: Convert.ToBase64String(bytes)
                    matrixNode.SetAttribute("data", kmoJacFile.JacInfo.data ?? "");

                    JACQUARDMATRIZENNode.AppendChild(matrixNode);
                    rootNode.AppendChild(JACQUARDMATRIZENNode);
                }
                // === P1 路径防御：确保目标目录存在，避免 XmlException ===
                string fullDestPath = Path.GetFullPath(xmlPath);
                string destDir = Path.GetDirectoryName(fullDestPath);
                if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
                    Directory.CreateDirectory(destDir);

                // 6. 保存文件
                document.Save(fullDestPath);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "SaveJacFile failed for path: {Path}", xmlPath);
                return false;
            }
        }

        /// <summary>
        /// 跨线程安全地取「扩展画布」按钮的勾选态。返回原始 bool?，所以调用点的 == true / == false 判定与直接读控件逐字等价（三态不变）。
        /// 为什么需要它：.zk 导出已由 FileLoadProgress.RunBusy 把 WriteZKFile 整段丢到线程池，而 GetJac16radix 仍要按扩展画布模式分流；
        /// 工作线程直接读 IsChecked 会撞上 Dispatcher.VerifyAccess 抛 InvalidOperationException（现场崩在导出 .zk 时）。
        /// 为什么 marshal 回来不会死锁：RunBusy 是 DispatcherFrame + PushFrame 的嵌套消息循环在等 Task，UI 线程没有阻塞在 Wait 上，
        /// Invoke 的委托会被那条消息循环取走。UI 线程自己调用时 CheckAccess 直接短路，行为与开销都不变。
        /// </summary>
        private static bool? GetExtendedCanvasCheck()
        {
            var btn = mainWin.ExtendedCanvasButton;
            return btn.CheckAccess() ? btn.IsChecked : btn.Dispatcher.Invoke(() => btn.IsChecked);
        }

        /// <summary>
        /// 生成 KMO XML 文件中的贾卡位图数据（每针 1 bit，按 jacOutRow 组横列打包成字节流）。
        /// 单贾卡(jacBarNum=1) 与 双贾卡(jacBarNum=2) 的运行时区别只集中在三处，其余按总宽走同一逻辑：
        /// ① 数据采集段外层按把数循环(单1遍/双2遍)，逐把读 colorDatas[jacIndex]；
        /// ② RT 段用 jacIndex=wid*jacBarNum/sumofRowWidth 反算行内第几把，双贾卡时前后半列各取自己那把的 RT；
        /// ③ #region 交叉处理——单贾卡内层循环不执行(退化恒等拷贝)，双贾卡才把两把沿花宽逐列交织进同一行。
        /// </summary>
        /// <param name="sumofRowWidth">所有贾卡并排后的总花宽 = 单把花宽(A+B+C...) × jacBarNum</param>
        /// <param name="rowHeight">位图总行数（= 有效花高 × jacOutRow）</param>
        /// <param name="jacOutRow">一次横向并排输出的横列数(2/4/8)，与贾卡把数无关</param>
        /// <param name="jacBarNum">贾卡把数：1=单贾卡，2=双贾卡（取自机型，非文件）</param>
        /// <param name="basicWidths">单把内的分块(A/B/C...)花宽数组</param>
        /// <param name="colorDatas">[贾卡把][分块][像素索引] 三级颜色号表；双贾卡时第 0 维长度为 2</param>
        /// <param name="oddEvenIndependentFlag">是否奇/偶纵列针独立取 OrgCode</param>
        /// <param name="OrgCode">颜色号→OffCode/RT 的配置表</param>
        /// <param name="RTbyColorFlag">是否按颜色号决定 RT（优先级高于按把 RT）</param>
        /// <param name="eachJacRT_list">每把贾卡的 RT，按 [把×2 + 奇偶纵列] 索引（双贾卡长度≥4）</param>
        /// <returns>交织+RT 处理后、按总花宽连续打包的贾卡字节流</returns>
        public static byte[] GetJac16radix(int sumofRowWidth, int rowHeight, int jacOutRow, int jacBarNum, int[] basicWidths,
            List<int[]>[] colorDatas, bool oddEvenIndependentFlag, List<OrgCodeConfigData> OrgCode, bool RTbyColorFlag, List<int> eachJacRT_list)
        {
            //本函数在 .zk 导出链上是跑在线程池里的（RunBusy 包装），控件状态一次取到本地：
            //下面两处分支共用同一份，既省掉重复 marshal，也保证同一次导出不会撕裂成「前半按扩展、后半按非扩展」。
            bool? extCanvasCheck = GetExtendedCanvasCheck();
            int jacIndex = 0;
            int tempjacOutRow = jacOutRow;//三工位临时使用
            int totalBmpHeight = rowHeight / jacOutRow;
            int progressRows = Math.Max(1, totalBmpHeight * Math.Max(1, jacBarNum));    //逐把逐行回报的分母（防 0 除，实际进不了循环时值用不上）
            List<int> colorRT_list = new List<int>();               //所有扩展后贾卡的颜色RT值[奇纵列针、偶纵列针]
            List<byte[]> bytesOffset_list = new List<byte[]>();          //RT处理前的原始offset
            List<byte[]> bytesOffsetByRT_list = new List<byte[]>();      //经过RT处理后的offset
            List<byte[]> bytesOffsetByEnd_list = new List<byte[]>();      //经过RT处理后交叉处理的offset
            List<byte> byte_jacData_list = new List<byte>();           //导出标准的16进制jac所有工艺数据
            string offCode = "";
            int colorIndex;
            OrgCodeConfigData orgCodeConfig;
            byte[] bytes = new byte[jacOutRow];
            byte[] bytes_RT = new byte[jacOutRow];
            int OddNeedle = 2;
            int eachJacWidth = CalcEachJacWidth(mainWin.expressList, mainWin.basicWidths);//扩展后的总花宽
            List<int> imageBoundary = new List<int>();
            //int[] imageBoundary = new int[jacBarNum * basicWidths.Length];//rowWidth  里面包含的所有边界
            int addwidth = 0;
            imageBoundary.Add(addwidth);
            for (int j = 0; j < basicWidths.Length; j++)
            {
                if (basicWidths[j] == 0) continue;
                addwidth = addwidth + basicWidths[j];
                imageBoundary.Add(addwidth);
            }
            //待jacIndex对应的bytesOffsetByRT_list生成后，再以jacOutRow组别，获得
            //以rowWidth计算restWidth
            int restWidth ;//总列数(三工位的需总宽*2)%8后的余数
#if ENABLE_SGW
            if (mainWin.machine != null && mainWin.machine.MachineName.EndsWith("_T"))
            {
                tempjacOutRow = jacOutRow * 2;
                restWidth = sumofRowWidth * 2 % 8;
            }
            else
#endif
            {
                restWidth = sumofRowWidth % 8;
            }
            if (extCanvasCheck == false)
            {
                //从贾卡1A,1B,1C,2A,2B,2C'顺序读取
                //【单/双贾卡】外层按把数循环：单贾卡只跑 jacIndex=0 一遍；双贾卡跑 0、1 两遍，
                //逐把把 colorDatas[jacIndex] 每列的 offCode 转成 bytes 串接进 bytesOffset_list / bytesOffsetByRT_list。
                //【2026-12-07 采集段提速：转换结果表化】转换只由 (OffCode, jacOutRow) 决定，而 OffCode 的取值域就是 OrgCode 那几条
                //（现场入口日志实测 OrgCode=9），所以本段的钱从来不在“转换”本身，而在每像素 new 两个 byte[]：
                //离线基准 _zkbench 里同样 5133 万次分配、只是不留引用只要 1.6s，留引用就涨到 11.0s（gen1=184/gen2=10、live 2.18GB）；
                //改成下面查表取共享引用后基准 0.69s。共享的安全性已核对：本分支下游「交织重排」只 Add 引用、「打包」只读，
                //唯一的原地写手在扩展画布分支的 RT 段（本分支进不去）；扩展画布分支一行未动（那边 Clone 换不来收益，基准 11.7s）。
                int convOrgCodeCount = OrgCode?.Count ?? 0;      //OrgCode 为 null 时整张表建成 null，逐像素落回原路径，抛出位置与改前一致
                int convColorMax = 0;
                for (int i = 0; i < convOrgCodeCount; i++)
                {
                    if (OrgCode[i].ColorIndex >= convColorMax) convColorMax = OrgCode[i].ColorIndex + 1;
                }
                //槽位 = (jacIndex*3 + OddNeedle)*convColorMax + colorIndex。OddNeedle 独立时取 0/1、否则恒 2，留 3 槽两种口径都装得下。
                byte[][] convTable = convColorMax > 0 ? new byte[jacBarNum * 3 * convColorMax][] : null;
                if (convTable != null)
                {
                    for (int i = 0; i < convOrgCodeCount; i++)
                    {
                        var cfg = OrgCode[i];
                        if (cfg.ColorIndex < 0 || cfg.OddNeedle < 0 || cfg.OddNeedle > 2 || cfg.JacIndex < 0 || cfg.JacIndex >= jacBarNum)
                            continue;       //这类键循环里本来就取不到（或颜色号为负），留给下面的原路径兜底
                        int slot = (cfg.JacIndex * 3 + cfg.OddNeedle) * convColorMax + cfg.ColorIndex;
                        if (convTable[slot] != null) continue;      //FindIndex 取首个匹配项，重复键必须只留第一条
                        //【2026-12-07 弹「错误」回归修复】建表段改成全表预转换后，一条 OffCode 为 null（或短于本次横列数）
                        //又不被任何像素引用的记录，今天起也会被碰——改前它根本进不了转换，故不弹框。
                        //ExtraFunc.dll 的 GetBytesListFromStrOffCode / …SGW 在 catch 里 Log.Error 被注释、只弹硬编码标题
                        //「错误」＋裸 ex.Message（null 串取 offCode[i] 抛「未将对象引用…」）并 return null。
                        //（现场实测一次导出只弹一次；下面像素回退路径每像素调用两次、要弹必是成对多次，故弹点必在本段。）
                        //按 DLL 实测契约（串长 >= 实参才不抛）先挡一道：挡下的槽位留 null，逐像素落回下面原路径，
                        //真有像素吃到这条，异常类型／次数／抛出位置都与提速改前逐位一致——不静默补数据。
                        if (cfg.OffCode == null || cfg.OffCode.Length < jacOutRow) continue;
                        convTable[slot] =
#if ENABLE_SGW
                            (mainWin.machine != null && mainWin.machine.MachineName.EndsWith("_T"))
                                ? RWFile.GetBytesListFromStrOffCodeSGW(cfg.OffCode, jacOutRow)   //三态版（每字符 2 位），副本已删净，计算体只在 ExtraFunc.dll 一份
                                :
#endif
                                RWFile.GetBytesListFromStrOffCode(cfg.OffCode, jacOutRow);       //结果按只读用，不需要原来那句“需不同 new”
                    }
                }
                long convPixelCount = (long)totalBmpHeight * sumofRowWidth;
                if (convPixelCount > 0 && convPixelCount <= int.MaxValue)
                {
                    //两项各 8B/条，一次到位省掉 List 翻倍搬迁（基准里这一项值约 0.3s，顺带消掉搬迁期间的堆峰）
                    bytesOffset_list.Capacity = (int)convPixelCount;
                    bytesOffsetByRT_list.Capacity = (int)convPixelCount;
                }
                for (jacIndex = 0; jacIndex < jacBarNum; jacIndex++)
                {
                    if (jacIndex >= jacBarNum) { continue; }
                    int[] jac_colorRT = new int[sumofRowWidth];      //贾卡的颜色RT值
                    //int jac_wid = 0;
                    //从下往上，逐行扫描，获得colorDatas_list和colorRT_list,---A1,B1,C1,每图第一行循环到最后一行，依此类推贾2贾3A2,B2,C2,A3,B3,C3
                    for (int hei = totalBmpHeight - 1; hei >= 0; hei--)
                    {
                        //采集段按“把 × 行”映射到 30~45；每行写一次 int，相对本行 sumofRowWidth 次像素读可忽略。
                        //.kmo 链（UI 线程）也会走到这里写它，但那个流程没人读 BusyPercent（只有 RunBusy 的 timer 读），显示不受影响。
                        Model.FileLoadProgress.BusyPercent = 30 + (jacIndex * totalBmpHeight + (totalBmpHeight - 1 - hei)) * 15 / progressRows;
                        for (int jacBlockIndex = 0; jacBlockIndex < basicWidths.Length; jacBlockIndex++)
                        {
                            if (basicWidths[jacBlockIndex] == 0)
                                continue;
                            for (int wid = 0; wid < basicWidths[jacBlockIndex]; wid++)
                            {
                                colorIndex = colorDatas[jacIndex][jacBlockIndex][hei * basicWidths[jacBlockIndex] + wid];       //jac_colorIndex[jac_wid]
                                if (oddEvenIndependentFlag)
                                    OddNeedle = (wid + 1) % 2;
                                //一次数组索引取回预先转换好的那份；OddNeedle 只会是 0/1/2（初值 2，奇偶独立时 (wid+1)%2），槽位必在界内
                                byte[] convBytes = (convTable != null && colorIndex >= 0 && colorIndex < convColorMax)
                                    ? convTable[(jacIndex * 3 + OddNeedle) * convColorMax + colorIndex]
                                    : null;
                                if (convBytes == null)
                                {
                                    //表里没有 = 这条键今天也一样落到 OrgCode[-1] 抛异常（或颜色号为负这类边角）。
                                    //原路走回去，保持异常类型/抛出点与改前一致，绝不静默补数据；这条路径正常导出中进不来，成本不计。
                                    int selOrgCodeIndex = OrgCode.FindIndex(x => x.ColorIndex == colorIndex && x.JacIndex == jacIndex && x.OddNeedle == OddNeedle);
                                    orgCodeConfig = OrgCode[selOrgCodeIndex];
                                    offCode = orgCodeConfig.OffCode;
                                    //将H/T数据转换为List<byte[]>
#if ENABLE_SGW
                                    if (mainWin.machine != null && mainWin.machine.MachineName.EndsWith("_T"))
                                    {
                                        bytes = RWFile.GetBytesListFromStrOffCodeSGW(offCode, jacOutRow);//三态版（每字符 2 位），副本已删净，计算体只在 ExtraFunc.dll 一份
                                        bytes_RT = RWFile.GetBytesListFromStrOffCodeSGW(offCode, jacOutRow);
                                    }
                                    else
#endif
                                    {
                                        bytes = RWFile.GetBytesListFromStrOffCode(offCode, jacOutRow); //bytes 与 bytes_RT 需不同new  否则bytesOffset_list与bytesOffsetByRT_list会指向同个内存地址
                                        bytes_RT = RWFile.GetBytesListFromStrOffCode(offCode, jacOutRow);
                                    }
                                    bytesOffset_list.Add(bytes);
                                    bytesOffsetByRT_list.Add(bytes_RT);
                                    continue;
                                }
                                bytesOffset_list.Add(convBytes);
                                bytesOffsetByRT_list.Add(convBytes);         //同实例：本分支下游只读，理由见上面那段说明
                            }
                        }
                    }
                }
            }
            else
            {
                //从下往上，逐行扫描，获得colorDatas_list和colorRT_list

                int rowWidth = sumofRowWidth;// eachJacWidth * mainWin.jacBarNum;  --sumofRowWidth传进来的值就是eachJacWidth * mainWin.jacBarNum  没必要重新计算增加解读量
                for (int hei = totalBmpHeight - 1; hei >= 0; hei--)
                {
                    //扩展画布分支：hei 在外层，直接按行映射到 30~45（与上面非扩展分支同一区间，两分支互斥不会回跳）
                    Model.FileLoadProgress.BusyPercent = 30 + (totalBmpHeight - 1 - hei) * 15 / totalBmpHeight;
                    //从贾卡1,1',2,2',3,3'顺序读取
                    for (jacIndex = 0; jacIndex < jacBarNum; jacIndex++)
                    {
                        int jac_colorRT = 0;      //单个扩展后贾卡的颜色RT值
                                                                        //int[] jac_colorIndex = new int[eachJacWidth];   //单个扩展后贾卡的colorIndex
                        int jac_wid = 0;
                        //按照扩展公式读取
                        foreach (var expressData in mainWin.expressList)
                        {
                            //根据扩展主体名称获取贾卡块序号 A,B,C,D,E,F
                            int jacBlockIndex = CustomConverter.LetterToInt(expressData.letter) - 1;
                            if (jacBlockIndex < 0)
                                continue;
                            //根据扩展循环次数和主体colorDatas，获取扩展后的colorDatas_list
                            for (int r = 0; r < expressData.repeat; r++)
                            {
                                //根据主体贾卡块宽度，逐列扫描
                                for (int wid = 0; wid < basicWidths[jacBlockIndex]; wid++)
                                {
                                    if (jacIndex >= jacBarNum) { continue; }
                                    if (oddEvenIndependentFlag)
                                        OddNeedle = (wid + 1) % 2;
                                    
                                    colorIndex = colorDatas[jacIndex][jacBlockIndex][hei * basicWidths[jacBlockIndex] + wid];       //jac_colorIndex[jac_wid]
                                    int selOrgCodeIndex = OrgCode.FindIndex(x => x.ColorIndex == colorIndex && x.JacIndex == jacIndex && x.OddNeedle == OddNeedle);
                                    //将H/T数据转换为List<byte[]>
                                    orgCodeConfig = OrgCode[selOrgCodeIndex];
                                    offCode = orgCodeConfig.OffCode;

#if ENABLE_SGW
                                    if (mainWin.machine != null && mainWin.machine.MachineName.EndsWith("_T"))
                                    {
                                        bytes = RWFile.GetBytesListFromStrOffCodeSGW(offCode, jacOutRow);//同上：三态版单一源在 DLL，与下面两态版 RWFile.GetBytesListFromStrOffCode 不可互替
                                        bytes_RT = RWFile.GetBytesListFromStrOffCodeSGW(offCode, jacOutRow);
                                    }
                                    else
#endif
                                    {
                                        bytes = RWFile.GetBytesListFromStrOffCode(offCode, jacOutRow); //bytes 与 bytes_RT 需不同new  否则bytesOffset_list与bytesOffsetByRT_list会指向同个内存地址
                                        bytes_RT = RWFile.GetBytesListFromStrOffCode(offCode, jacOutRow);
                                    }
                                    bytesOffset_list.Add(bytes);
                                    bytesOffsetByRT_list.Add(bytes_RT);
                                    if (RTbyColorFlag)
                                    {
                                        if (oddEvenIndependentFlag)
                                        {
                                            if (jac_wid % 2 == 0)
                                                jac_colorRT = orgCodeConfig.ColorOddRT;
                                            else
                                                jac_colorRT = orgCodeConfig.ColorEvenRT;
                                        }
                                        else
                                            jac_colorRT = orgCodeConfig.ColorRT;
                                        colorRT_list.Add(jac_colorRT);
                                    }
                                    jac_wid++;
                                }
                            }
                            //获取扩展后的颜色号list
                            //colorDatas_list.Add(colorIndex);
                        }
                    }
                }
                //待jacIndex对应的bytesOffsetByRT_list生成后，再以jacOutRow组别，获得
                //以rowWidth计算restWidth

                //为了RT处理方便（同一横列数据右移），还是要二维循环移位
                for (int hei = 0; hei < totalBmpHeight; hei++)
                {
                    Model.FileLoadProgress.BusyPercent = 45 + hei * 15 / totalBmpHeight;      //RT 二维移位段，45~60
                    for (int wid = 0; wid < rowWidth; wid++)    //以所有扩展后贾卡图的宽度
                    {
                        jacIndex = wid / eachJacWidth;
                        //将bytesOffset_list按每jacOutRow处理RT后，得到bytesOffsetByRT_list
                        for (int index = 0; index < tempjacOutRow; index++)
                        {
                            int RT_offset = 0;
                            if (eachJacRT_list[jacIndex * 2 + wid % 2] != 0 || RTbyColorFlag)   //wid % 2 是奇偶纵列的判断
                            {
                                //根据RT偏移规则，计算当前bit是否偏移，1表示偏移，0表示不偏移 偶数横列右移或左移一位、二位
                                //当单个扩展后贾卡RT!=0 或 按颜色号判断处理RT（包括奇纵列RT!=0 或 偶纵列RT!=0 或 全针RT!=0）
                                switch (tempjacOutRow)
                                {
                                    case 2:
                                        RT_offset = index & 1;
                                        break;
                                    case 4:
                                        RT_offset = (index >> 1) & 1;   // 同时右移两行 10，11
                                        break;
                                    case 8:
                                        RT_offset = (index >> 2) & 1;   // 同时右移四行 100，101，110，111
                                        break;
                                    case 16:
                                        RT_offset = (index >> 3) & 1;   // 同时右移8行
                                        break;
                                }
                            }
                            //Debug.WriteLine("RT_offset=" + RT_offset);

                            if (RT_offset == 1)
                            {
                                if (RTbyColorFlag)  //颜色RT优先级高于贾卡RT
                                {
                                    switch (colorRT_list[hei * rowWidth + wid])
                                    {
                                        case -2:
                                            if (wid == (eachJacWidth - 2 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + jacIndex * eachJacWidth][index];
                                            else if (wid == eachJacWidth - 1 + jacIndex * eachJacWidth)
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + jacIndex * eachJacWidth + 1][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid + 2][index];
                                            break;

                                        case -1:
                                            if (wid == (eachJacWidth - 1 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + jacIndex * eachJacWidth][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid + 1][index];
                                            break;

                                        case 0:
                                            bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid][index];
                                            break;

                                        case 1:
                                            if (wid == (0 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + (jacIndex + 1) * eachJacWidth - 1][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid - 1][index];
                                            break;

                                        case 2:
                                            if (wid == (0 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + (jacIndex + 1) * eachJacWidth - 2][index];
                                            else if (wid == (1 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + (jacIndex + 1) * eachJacWidth - 1][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid - 2][index];
                                            break;
                                    }
                                }
                                else
                                {
                                    switch (eachJacRT_list[jacIndex * 2 + wid % 2])
                                    {
                                        case -2:
                                            if (wid == (eachJacWidth - 2 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth  + jacIndex * eachJacWidth][index];
                                            else if (wid == eachJacWidth - 1 + jacIndex * eachJacWidth)
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + jacIndex * eachJacWidth + 1][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid + 2][index];
                                            break;

                                        case -1:
                                            if (wid == (eachJacWidth - 1 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + jacIndex * eachJacWidth][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid + 1][index];
                                            break;

                                        case 0:
                                            bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid][index];
                                            break;

                                        case 1:
                                            if (wid == (0 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + (jacIndex + 1) * eachJacWidth - 1][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid - 1][index];
                                            break;

                                        case 2:
                                            if (wid == (0 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + (jacIndex + 1) * eachJacWidth - 2][index];
                                            else if (wid == (1 + jacIndex * eachJacWidth))
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + (jacIndex + 1) * eachJacWidth - 1][index];
                                            else
                                                bytesOffsetByRT_list[hei * rowWidth + wid][index] = bytesOffset_list[hei * rowWidth + wid - 2][index];
                                            break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            #region 交叉处理
            //【单/双贾卡分水岭】把各把数据重排为"沿花宽逐列交织"的一行：
            //单贾卡 jacBarNum=1 → 内层 for(jacIndex=1;jacIndex<1) 不执行，本段退化为原序整体拷贝(不做交织)；
            //双贾卡 jacBarNum=2 → 每行按单把宽(sumofRowWidth/jacBarNum)遍历 wid，每个 wid 先放贾卡0、再插贾卡1
            //（贾卡1 索引带 jacIndex*(总数/jacBarNum) 偏移），使一行内两把针位交错——这正是导出双贾卡数据"交叉"的成因，回读须按同款口径反交叉。
            if (extCanvasCheck == false)
            {
                for (int hei = 0; hei < totalBmpHeight; hei++)
                {
                    Model.FileLoadProgress.BusyPercent = 60 + hei * 5 / totalBmpHeight;      //交织重排段，60~65
                    for (int wid = 0; wid < sumofRowWidth / jacBarNum; wid++)
                    {
                        bytesOffsetByEnd_list.Add(bytesOffsetByRT_list[hei * sumofRowWidth / jacBarNum + wid]);
                        //第2把贾卡的索引偏移量 = jacIndex * (总数 / jacBarNum) + hei * sumofRowWidth / jacBarNum + wid
                        for (jacIndex = 1; jacIndex < jacBarNum; jacIndex++)
                        {
                            bytesOffsetByEnd_list.Add(bytesOffsetByRT_list[jacIndex * (bytesOffsetByRT_list.Count / jacBarNum) + hei * sumofRowWidth / jacBarNum + wid]);
                        }
                    }
                }
            }
            else
            {
                for(int hei = 0; hei < totalBmpHeight; hei++)
                {
                    Model.FileLoadProgress.BusyPercent = 60 + hei * 5 / totalBmpHeight;      //交织重排段（扩展画布口径），60~65
                    for (int wid = 0; wid < sumofRowWidth / jacBarNum; wid++)
                    {
                        bytesOffsetByEnd_list.Add(bytesOffsetByRT_list[hei * sumofRowWidth + wid]);
                        //第2把贾卡的索引偏移量 = jacIndex * (总数 / jacBarNum) + hei * sumofRowWidth / jacBarNum + wid
                        for (jacIndex = 1; jacIndex < jacBarNum; jacIndex++)
                        {
                            bytesOffsetByEnd_list.Add(bytesOffsetByRT_list[jacIndex * eachJacWidth + hei * sumofRowWidth + wid]);
                        }
                    }
                } 
            }
            #endregion
            bytesOffsetByRT_list = bytesOffsetByEnd_list;
            //每个贾卡逐行完成数据组合
            int w = 0;
            byte tmpbyte_jacData;

            for (int hei = 0; hei < totalBmpHeight; hei++)
            {
                Model.FileLoadProgress.BusyPercent = 65 + hei * 5 / totalBmpHeight;          //按 jacOutRow 压成 bit 流的打包段，65~70
                for (int index = 0; index < jacOutRow; index++)
                {
#if ENABLE_SGW
                    if (mainWin.machine != null && mainWin.machine.MachineName.EndsWith("_T"))
                    {
                        if (sumofRowWidth >= 4)
                        {
                            for (w = 0; w + 4 <= sumofRowWidth; w += 4)
                            {
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2 + 1] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2 + 1] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index * 2] << 3 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index * 2 + 1] << 2 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index * 2] << 1 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index * 2 + 1]);
                                byte_jacData_list.Add(tmpbyte_jacData);
                            }
                        }
                        switch (restWidth)
                        {
                            case 1:
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2] << 7);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 2:
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2 + 1] << 6);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 3:
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2 + 1] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2] << 5);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 4:
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2 + 1] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2 + 1] << 4);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 5:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 4][index] << 3);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 6:
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2 + 1] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2 + 1] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index * 2] << 3 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index * 2 + 1] << 2);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 7:
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index * 2 + 1] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index * 2 + 1] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index * 2] << 3 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index * 2 + 1] << 2 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index * 2] << 1);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;
                        }
                    }
                    else
#endif
                    {
                        if (sumofRowWidth >= 8)
                        {
                            for (w = 0; w + 8 <= sumofRowWidth; w += 8)
                            {
                                tmpbyte_jacData = Convert.ToByte(
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 4][index] << 3 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 5][index] << 2 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 6][index] << 1 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 7][index]);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                //Debug.WriteLine("hei * rowWidth + jacIndex * eachJacWidth + w=" + (hei * rowWidth + jacIndex * eachJacWidth + w));
                            }
                        }
                        switch (restWidth)
                        {
                            case 1:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 2:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 3:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index] << 5);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 4:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index] << 4);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 5:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 4][index] << 3);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 6:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 4][index] << 3 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 5][index] << 2);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;

                            case 7:
                                tmpbyte_jacData = Convert.ToByte(bytesOffsetByRT_list[hei * sumofRowWidth + w][index] << 7 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 1][index] << 6 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 2][index] << 5 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 3][index] << 4 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 4][index] << 3 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 5][index] << 2 |
                                    bytesOffsetByRT_list[hei * sumofRowWidth + w + 6][index] << 1);
                                byte_jacData_list.Add(tmpbyte_jacData);
                                break;
                        }
                    }
                }
            }
            return byte_jacData_list.ToArray();
        }

        /// <summary>
        /// 清理 XML 属性值中的非法控制字符（保留 \t \n \r），防止 XmlDocument 抛 XmlException
        /// </summary>
        private static string SanitizeXmlText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s, @"[\x00-\x08\x0B\x0C\x0E-\x1F]", "");
        }

        /// <summary>
        /// 保存EL数据到XML文件（含安全加固：前置校验、快照隔离、控制字符清理、异常兜底）
        /// </summary>
        public static bool SaveXMLELFile(string tmpKmoElFilePath, KMOELFile kmoELFile)
        {
            try
            {
                // === P0 前置校验 ===
                if (string.IsNullOrEmpty(tmpKmoElFilePath)) return false;
                if (mainWin?.machine?.GuideBars == null) return false;
                if (mainWin.jacOutRow <= 0) return false;
                if (mainWin.basicWidths == null) return false;
                if (mainWin.LappingdataTable == null) return false;

                // === P1 一次性快照，消除跨线程竞态 ===
                string snapProductName = mainWin.productName ?? "";
                string snapMachineName = mainWin.machineName ?? "";
                string snapMachineGauge = mainWin.machineGauge ?? "";
                int snapELHeight = mainWin.newPtnHeight;            //EL横列数
                int snapJacBarNum = mainWin.jacBarNum;
                int snapJacOutRow = mainWin.jacOutRow;
                int snapTotalBmpHeight = mainWin.totalBmpHeight;
                int[] snapBasicWidths = (int[])mainWin.basicWidths.Clone();
                var snapExpressList = MainWindow.DeepCopy(mainWin.expressList);
                var snapGuideBars = mainWin.machine.GuideBars;
                var snapLappingTable = mainWin.LappingdataTable;
                int snapPtnBarNum = mainWin.ptnBarNum;
                int snapFullWidth = mainWin.fullWidth;                                //门幅(英寸)

                // === P0 DateTime 直接用 Now，不再 ToString→ParseExact（避免非中文 locale FormatException） ===
                DateTime dateTime = DateTime.Now;
                string outputDateStr = dateTime.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
                // 正则提取所有数字（已加 null 保护 via snap）
                string strGauge = Regex.Replace(snapMachineGauge, "[^0-9]", "");

                kmoELFile.FileInfo = new KMO_FileInfo()
                {
                    productName = SanitizeXmlText(snapProductName),
                    machineName = SanitizeXmlText(snapMachineName),
                    musterDatum = outputDateStr,
                    elRowHeight = snapELHeight,
                    feinheit = strGauge,
                    provider = "ZAYKA",
                    provided_on = outputDateStr,
                    mc_breite_zoll = snapFullWidth,                 //门幅(英寸)，来自幅宽扩展窗口
                    memo = ""
                };

                List<int> widths = snapBasicWidths.ToList();
                // 找到最后一个不为 0 的元素的索引
                int lastIndex = widths.FindLastIndex(w => w != 0);
                if (lastIndex != -1)
                {
                    // 截取到最后一个非零元素（包含该元素）
                    widths = widths.GetRange(0, lastIndex + 1);
                }
                else
                {
                    // 如果全是 0 或者列表为空，则清空列表
                    widths.Clear();
                }
                int eachJacWidth = CalcEachJacWidth(mainWin.expressList, mainWin.basicWidths);//扩展后的总花宽
                if(mainWin.ExtendedCanvasButton.IsChecked == true)
                {
                    widths.Clear();
                    widths.Add(eachJacWidth);
                    kmoELFile.ELExt = new KMO_ELExt()
                    {
                        numOfExtend = 1,
                        expressList = "a*1",
                        basicWidths = widths
                    };
                }
                else
                {
                    kmoELFile.ELExt = new KMO_ELExt()
                    {
                        numOfExtend = widths.Count,
                        expressList = NormalizeFormula(MainWindow.DeepCopy(CustomConverter.ExpressToString(snapExpressList))),
                        basicWidths = widths
                    };
                }

                List<int> combType = new List<int>();
                List <int> combActive = new List<int>();
                List<int> combLoop = new List<int>();
                List<int> minUeber = new List<int>();
                List<int> maxUeber = new List<int>();
                List<int> min_EL = new List<int>();
                List<int> max_EL = new List<int>();
                List<int> min_AccEL = new List<int>();
                List<int> max_AccEL = new List<int>();
                //花梳参数
                List<int> needleNum = new List<int>();
                List<List<int>> combPos = new List<List<int>>();
                List<int> combZero = new List<int>();
                // 2. 机型参数提取（使用 LINQ 简化批量赋值）
                var guideBars = snapGuideBars;
                combType = guideBars.Select(gb =>
                {
                    switch (gb.GuideBarType)
                    {
                        case Global_MCBTYPE.COMB_GROUND:
                        case Global_MCBTYPE.COMB_JIANGESHA:
                            return Global_CBTYPE.COMB_GROUND;

                        case Global_MCBTYPE.COMB_CHENWEI_JB:
                        case Global_MCBTYPE.COMB_CHENGQUAN_JB:
                        case Global_MCBTYPE.COMB_YASHA_JB:
                        case Global_MCBTYPE.COMB_FUWEN_JB:
                        case Global_MCBTYPE.COMB_PUWEI:
                        case Global_MCBTYPE.COMB_MAOQUAN:
                        case Global_MCBTYPE.COMB_MAORONG:
                            return Global_CBTYPE.COMB_CHENWEI_JB;

                        case Global_MCBTYPE.COMB_CHENWEI_PB:
                            return Global_CBTYPE.COMB_CHENWEI_PB;

                        case Global_MCBTYPE.COMB_CHENGQUAN_PB:
                        case Global_MCBTYPE.COMB_YASHA_PB:
                            return Global_CBTYPE.COMB_CHENGQUAN_PB;

                        default:
                            return 0; // 建议给一个默认值，防止未匹配的情况
                    }
                }).ToList();

                // 其他基础属性直接通过 Select 提取
                combActive = guideBars.Select(g => g.Usage).ToList();
                for (int i = 0; i < guideBars.Count; i++)
                {
                    combLoop.Add(snapELHeight);  //行程
                }
                minUeber = guideBars.Select(g => g.MinFNPitch).ToList();
                maxUeber = guideBars.Select(g => g.MaxFNPitch).ToList();
                min_EL = guideBars.Select(g => g.MinSL).ToList();
                max_EL = guideBars.Select(g => g.MaxSL).ToList();
                min_AccEL = guideBars.Select(g => g.Min_AccEL).ToList();
                max_AccEL = guideBars.Select(g => g.Max_AccEL).ToList();

                // 3. 处理花梳的特殊逻辑
                if (snapPtnBarNum > 0)
                {
                    // 直接在循环中初始化，避免多次判断
                    for (int i = 0; i < guideBars.Count; i++)
                    {
                        combPos.Add(new List<int>()); // 测试贾卡的后面花梳需要写入具体数据
                        combZero.Add(0);              // 零位
                        needleNum.Add(0);             // 测试贾卡的后面花梳需要写入具体数据
                    }
                }

                // 4. 提取 LappingData (摆梭数据)
                List<List<(int, int, int, int)>> nd_Datas = new List<List<(int, int, int, int)>>();

                // 提前筛选出需要的列，避免在行循环中重复判断
                var targetColumns = snapLappingTable.Columns.Cast<DataColumn>()
                    .Where(col => col.ColumnName.StartsWith("GB") || col.ColumnName.StartsWith("PB") || col.ColumnName.StartsWith("JB"))
                    .ToList();

                foreach (DataColumn targetColumn in targetColumns)
                {
                    string GBname = targetColumn.ColumnName;
                    List<(int, int, int, int)> nd_Data = new List<(int, int, int, int)>();

                    // 根据针床数决定每KG行数：单针床或双针床无前景床数据=2(UL,UeL)，双针床有数据=4(UL,UeL,VL,VeL)
                    int valsPerKG = (mainWin.needleBedNum == 1 || mainWin.useSingleBedRows) ? 2 : 4;
                    for (int j = 0; j + valsPerKG - 1 < snapLappingTable.Rows.Count; j += valsPerKG)
                    {
                        int val1 = snapLappingTable.Rows[j][GBname].ObjToInt();
                        int val2 = snapLappingTable.Rows[j + 1][GBname].ObjToInt();
                        int val3 = (valsPerKG == 4) ? snapLappingTable.Rows[j + 2][GBname].ObjToInt() : 0;
                        int val4 = (valsPerKG == 4) ? snapLappingTable.Rows[j + 3][GBname].ObjToInt() : 0;
                        nd_Data.Add((val1, val2, val3, val4));
                    }

                    // 导出 KG 条数口径：每梳应输出 花高KG数 = newPtnHeight（一个横列=1个KG）。
                    // 表已按花高填满时 nd_Data_len 即等于 targetKG，不补齐；仅当表数据短于花高（如缩至最小循环未扩展）才整遍循环体补齐。
                    // （旧判据拿 KG 条数与 totalBmpHeight×jacOutRow 的位图行数比较，量纲不符，实测把 868 撑成 283836）
                    int targetKG = snapELHeight;
                    int nd_Data_len = nd_Data.Count;
                    if (nd_Data_len > 0 && nd_Data_len < targetKG)
                    {
                        for (int rep = 0; rep < targetKG / nd_Data_len; rep++)
                        {
                            for (int k = 0; k < nd_Data_len; k++)
                            {
                                nd_Data.Add(nd_Data[k]);
                            }
                        }
                    }
                    nd_Datas.Add(nd_Data);
                }

                // 如果 mainWin.main_KmoELFile 为空，则创建并初始化 CombSet，否则直接使用现有的
                kmoELFile.CombSet = mainWin?.main_KmoELFile?.CombSet ?? new KMO_CombSet()
                {
                    combType = combType,        // 读取梳栉类型
                    combActive = combActive,    // Usage   梳栉使能
                    combLoop = combLoop,        // 链块长度/循环数   laenge   CBD
                    minUeber = minUeber,        // 最小针前移针距离   minUeberlegungssprung
                    maxUeber = maxUeber,        // 最大针前移针距离   maxUeberlegungssprung
                    min_EL = min_EL,            // 最小横移   minVersatzsprung
                    max_EL = max_EL,            // 最大横移   maxVersatzsprung
                    min_AccEL = min_AccEL,      // 最小累计横移   zulMinKG
                    max_AccEL = max_AccEL,      // 最大累计横移   zulMaxKG
                    nd_Data = nd_Datas,         // 针前, 针背数据 KG Uel,UL
                    needleNum = needleNum,      //单把花梳装针数   anzahlFadenfuehrer
                    combPos = combPos,          //单把花梳穿针位   FADENFUEHRER  position[combLoopNum]
                    combZero = combZero,        //梳栉零位   position[0]
                };

                // Bug修复(编辑值丢失)：打开过 .kmo 时上方 `??` 走左支复用原文件 CombSet，其 nd_Data 仍是打开时的旧值，表派生的 nd_Datas 被短路丢弃；
                // 此处无论走哪条分支，摆梭数码一律采用从垫纱数码表重建的 nd_Datas（其余梳栉参数保持原文件/机型口径），确保“改表→导出→重开”能还原编辑值。
                kmoELFile.CombSet.nd_Data = nd_Datas;

                XmlDocument document = new XmlDocument();
                // 2. 创建根节点 PROCADMUSTER
                XmlElement rootNode = document.CreateElement("PROCADMUSTER");
                // 提取局部变量，简化后续调用
                var fileInfo = kmoELFile.FileInfo;
                // P3: 版本号只暴露 major.minor，不泄露完整 build/revision
                var asmVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                string versionStr = asmVer != null ? $"{asmVer.Major}.{asmVer.Minor}" : "1.0";
                kmoELFile.FileInfo.providerSoftware = "ZKCAD " + versionStr;
                Version version = new Version(versionStr);
                // 批量设置属性（全部增加了空值保护）
                rootNode.SetAttribute("formatVersion", version.ToString(2));
                rootNode.SetAttribute("musterName", fileInfo?.productName ?? "");                    //文件名称
                rootNode.SetAttribute("maschinenName", fileInfo?.machineName ?? "");                 //机型名称
                rootNode.SetAttribute("musterDatum", fileInfo?.musterDatum ?? "");                   //机型日期
                rootNode.SetAttribute("musterLaenge", fileInfo?.elRowHeight.ToString() ?? "0");      //EL横列数
                rootNode.SetAttribute("feinheit", fileInfo?.feinheit?.ToString() ?? "");              //machine guage
                rootNode.SetAttribute("Provider", fileInfo?.provider ?? "");                         //工艺厂商
                rootNode.SetAttribute("Provided_on", fileInfo?.provided_on ?? "");                   //导出日期
                rootNode.SetAttribute("ProviderSoftware", fileInfo?.providerSoftware ?? "");                //软件版本信息
                rootNode.SetAttribute("mc_breite_zoll", fileInfo?.mc_breite_zoll.ToString() ?? "");      //门幅
                rootNode.SetAttribute("Memo", fileInfo?.memo ?? "");                                        //未知
                document.AppendChild(rootNode);
                // 3. 幅宽扩展
                XmlElement widthNode = document.CreateElement("BREITENAUFBAU");
                var elExt = kmoELFile.ELExt;
                widthNode.SetAttribute("AnzahlTeilRapporte", elExt?.numOfExtend.ToString() ?? "0");   //不同贾卡block的数量
                widthNode.SetAttribute("Formel", SanitizeXmlText(elExt?.expressList ?? ""));
                widthNode.SetAttribute("Hauptrapport", "-1");                                           //"主报告" 待用

                if (elExt?.basicWidths != null)
                {
                    foreach (int w in elExt.basicWidths)
                    {
                        XmlElement teilNode = document.CreateElement("TEILRAPPORT");
                        // 假设 mainWin.jacBarNum 在此处有效且不为0,当为0时为非贾卡工艺  默认宽度为basicWidths
                        if (snapJacBarNum == 0)
                        {
                            teilNode.SetAttribute("breite", w.ToString());
                        }
                        else
                        {
                            teilNode.SetAttribute("breite", (w * snapJacBarNum).ToString());
                        }
                        widthNode.AppendChild(teilNode);
                    }
                }
                rootNode.AppendChild(widthNode);
                // 4. 梳栉信息
                XmlElement barrenNode = document.CreateElement("BARREN");
                var combSet = kmoELFile.CombSet;
                int combCount = combSet?.nd_Data?.Count ?? 0;
                barrenNode.SetAttribute("barrenzahl", combCount.ToString());
                // 需访问的集合数据
                for (int i = 0; i < combCount; i++)
                {
                    // 4.1 梳栉节点
                    XmlElement barreNode = document.CreateElement("BARRE");
                    int currentCombType = (combSet.combType != null && i < combSet.combType.Count) ? combSet.combType[i] : 0;
                    barreNode.SetAttribute("barrentyp", currentCombType.ToString());
                    barreNode.SetAttribute("barreAktiv", (combSet.combActive?.ElementAtOrDefault(i) ?? 0).ToString());
                    barrenNode.AppendChild(barreNode);
                    // 4.2 链块数据节点
                    // 对应读取代码中的 //KETTE
                    XmlElement ketteNode = document.CreateElement("KETTE");
                    ketteNode.SetAttribute("zulMaxKG", (combSet.max_AccEL?.ElementAtOrDefault(i) ?? 0).ToString());                // 最大累计横移
                    ketteNode.SetAttribute("zulMinKG", (combSet.min_AccEL?.ElementAtOrDefault(i) ?? 0).ToString());                // 最小累计横移
                    ketteNode.SetAttribute("maxVersatzsprung", (combSet.max_EL?.ElementAtOrDefault(i) ?? 0).ToString());           // 最大横移
                    ketteNode.SetAttribute("minVersatzsprung", (combSet.min_EL?.ElementAtOrDefault(i) ?? 0).ToString());           // 最小横移
                    ketteNode.SetAttribute("maxUeberlegungssprung", (combSet.maxUeber?.ElementAtOrDefault(i) ?? 0).ToString());    // 最大针前移针距离
                    ketteNode.SetAttribute("minUeberlegungssprung", (combSet.minUeber?.ElementAtOrDefault(i) ?? 0).ToString());    // 最小针前移针距离
                    ketteNode.SetAttribute("laenge", (combSet.combLoop?.ElementAtOrDefault(i) ?? 0).ToString());                   // 链块长度/循环数
                    // 遍历该梳栉下的每一个横列
                    // 注意：读取代码只读取了 UeL 和 UL，这里写入也保持一致
                    if (combSet.nd_Data != null && i < combSet.nd_Data.Count)
                    {
                        bool isDualBed = (mainWin.needleBedNum != 1);
                        // 仅"有VL/VeL的真双针床"才写 VL/VeL；双针床无VL/VeL格式(useSingleBedRows)保持每条目只出 UL/UeL，避免破坏原格式
                        bool writeVLVeL = isDualBed && !mainWin.useSingleBedRows;
                        foreach (var nd in combSet.nd_Data[i])
                        {
                            //fbnf=VeL,fbnb=VL,bbnf=UeL,bbnb=UL
                            XmlElement kgNode = document.CreateElement("KG");
                            kgNode.SetAttribute("UL", nd.bbnb.ToString());
                            kgNode.SetAttribute("UeL", nd.bbnf.ToString());
                            if (writeVLVeL)
                            {
                                kgNode.SetAttribute("VL", nd.fbnb.ToString());
                                kgNode.SetAttribute("VeL", nd.fbnf.ToString());
                            }
                            ketteNode.AppendChild(kgNode);
                        }
                    }
                    barreNode.AppendChild(ketteNode);
                    // 4.3 导纱针/穿经列表 FADENFUEHRERLISTE
                    XmlElement ffListeNode = document.CreateElement("FADENFUEHRERLISTE");
                    // 判断是否为花梳（PB类），并安全获取装针数
                    bool isPatternBar = (currentCombType == Global_CBTYPE.COMB_CHENWEI_PB || currentCombType == Global_CBTYPE.COMB_CHENGQUAN_PB);
                    int currentNeedleNum = (combSet.needleNum != null && i < combSet.needleNum.Count) ? combSet.needleNum[i] : 0;
                
                    if (isPatternBar && currentNeedleNum > 0 && combSet.combPos != null && i < combSet.combPos.Count)
                    {
                        ffListeNode.SetAttribute("anzahlFadenfuehrer", currentNeedleNum.ToString());
                        // 写入每个导纱针的位置
                        foreach (int pos in combSet.combPos[i])
                        {
                            XmlElement ffNode = document.CreateElement("FADENFUEHRER");
                            ffNode.SetAttribute("position", pos.ToString());
                            ffListeNode.AppendChild(ffNode);
                        }
                    }
                    else
                    {
                        ffListeNode.SetAttribute("anzahlFadenfuehrer", "0");
                    }
                    barreNode.AppendChild(ffListeNode);
                    barrenNode.AppendChild(barreNode);
                }
                rootNode.AppendChild(barrenNode);

                string xmlContent = document.OuterXml;

                // === P1 路径防御：确保目标路径合法且目录存在 ===
                string fullDestPath = Path.GetFullPath(tmpKmoElFilePath);
                string destDir = Path.GetDirectoryName(fullDestPath);
                if (string.IsNullOrEmpty(destDir)) return false;
                if (!Directory.Exists(destDir)) Directory.CreateDirectory(destDir);

                return EncryAlgorithm.EncryXmlToKMOELFile(xmlContent, fullDestPath);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "SaveELFile failed for path: {Path}", tmpKmoElFilePath);
                return false;
            }
        }

        /// <summary>
        /// 生成 KMO 导出所需的 keys.xml（安全加固 + STEMPEL 方案 B）。
        ///  - MD5    ：msr_el.xml 加密后文件字节的大写十六进制 MD5（Karl Mayer 标准，与参考样例验证一致）；
        ///  - STEMPEL：64 hex 大写，布局 = [8 hex Unix秒 UTC（uint32，2106 年前有效）] + [56 hex SHA-256(文件字节) 前 28 字节]；
        ///             机器端不校验此值；时间前缀可程序化复原为 DateTime，哈希后缀提供 224-bit 完整性信号；
        ///             解码：DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(stempel.Substring(0,8), 16)).UtcDateTime；
        ///  - CRYPT  ：固定 "ALGO_1"。
        /// 加固：try/catch + 前置校验 + 路径 GetFullPath + 目录预创建 + XmlDocument 序列化 + 失败返 false。
        /// </summary>
        public static bool SaveXMLKeyFile(string keysFilePath, string msrElFilePath)
        {
            try
            {
                // === P0 前置校验 ===
                if (string.IsNullOrWhiteSpace(keysFilePath))
                    throw new ArgumentException("keys FilePath empty", nameof(keysFilePath));
                if (string.IsNullOrWhiteSpace(msrElFilePath) || !File.Exists(msrElFilePath))
                    throw new FileNotFoundException("EL file missing", msrElFilePath);

                byte[] msrElBytes = File.ReadAllBytes(msrElFilePath);

                // === MD5（32 hex 大写）===
                string md5Upper;
                using (var md5 = System.Security.Cryptography.MD5.Create())
                {
                    md5Upper = BitConverter.ToString(md5.ComputeHash(msrElBytes)).Replace("-", "");
                }

                // === STEMPEL 时间前缀：8 hex Unix秒 UTC（uint32）===
                // 当前 Unix 秒 ~1.79e9，uint32 上限 4.29e9（到 2106 年），X8 格式自动零填充
                long unixSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                uint unixSecU32 = (uint)(unixSec & 0xFFFFFFFFL);   // 2106 年后自然 wrap，与参考格式共容
                string timePrefix = unixSecU32.ToString("X8", CultureInfo.InvariantCulture);

                // === STEMPEL 哈希后缀：SHA-256(文件字节) 前 28 字节 = 56 hex ===
                string sha256Full;
                using (var sha256 = System.Security.Cryptography.SHA256.Create())
                {
                    sha256Full = BitConverter.ToString(sha256.ComputeHash(msrElBytes)).Replace("-", "");
                }
                string stempelUpper = timePrefix + sha256Full.Substring(0, 56);
                // 断言：总长必须 64，格式必须匹配参考样例
                System.Diagnostics.Debug.Assert(stempelUpper.Length == 64,
                    $"STEMPEL length must be 64, got {stempelUpper.Length}");

                // === 路径防御 ===
                string fullKeysPath = Path.GetFullPath(keysFilePath);
                string keysDir = Path.GetDirectoryName(fullKeysPath);
                if (!string.IsNullOrEmpty(keysDir) && !Directory.Exists(keysDir))
                    Directory.CreateDirectory(keysDir);

                // === XmlDocument 序列化（防未来属性值引入特殊字符时炸 XML）===
                var doc = new XmlDocument();
                XmlElement keysRoot = doc.CreateElement("KEYS");
                XmlElement msrElNode = doc.CreateElement("MSR_EL");
                msrElNode.SetAttribute("MD5", md5Upper);
                msrElNode.SetAttribute("STEMPEL", stempelUpper);
                msrElNode.SetAttribute("CRYPT", "ALGO_1");
                keysRoot.AppendChild(msrElNode);
                doc.AppendChild(keysRoot);

                // UTF8 无 BOM，与参考样例一致
                using (var writer = new StreamWriter(fullKeysPath, false, new UTF8Encoding(false)))
                {
                    doc.Save(writer);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Save Key File failed.", keysFilePath, msrElFilePath);
                return false;
            }
        }
        #endregion
        /// <summary>
        /// 标准化公式，移除*1和+0/-0（保留有效运算）
        /// </summary>
        /// <param name="formula">原始公式字符串</param>
        /// <returns>标准化后的公式</returns>
        public static string NormalizeFormula(string formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return string.Empty;

            // 步骤1：移除所有空格（统一格式）
            string temp = formula.Replace(" ", "");

            // 步骤2：正则替换 *1（匹配：任意字符/数字后接*1，避免单独1被替换）
            // 正则说明：(?<=[\w\d]) 正向后顾，确保*1前是有效字符（字母/数字）
            temp = Regex.Replace(temp, @"(?<=[\w\d])\*1", "");

            // 步骤3：正则替换 +0（匹配：+0，排除比如10、a0等场景）
            // 正则说明：(?<=[\w\d\+\-\*\/]) 确保+0前是运算符号/有效字符，避免开头0误删
            temp = Regex.Replace(temp, @"(?<=[\w\d\+\-\*\/])\+0", "");

            // 步骤4：正则替换 -0（逻辑同+0）
            temp = Regex.Replace(temp, @"(?<=[\w\d\+\-\*\/])\-0", "");

            // 步骤5：处理开头的+0/-0（比如 "0+a" → "a"、"-0+b" → "b"）
            temp = Regex.Replace(temp, @"^(\+0|\-0)", "");
            // 处理开头单独的0（比如 "0*a" → "*a" 需修正为 "a"）
            temp = Regex.Replace(temp, @"^0(?=[\*\+\-\/])", "");

            // 步骤6：清理连续的运算符号（比如 "a++b" → "a+b"）
            temp = Regex.Replace(temp, @"(\+){2,}", "+");
            temp = Regex.Replace(temp, @"(\-){2,}", "-");
            temp = Regex.Replace(temp, @"(\*){2,}", "*");
            temp = Regex.Replace(temp, @"(\/){2,}", "/");

            // 处理开头多余的运算符号（比如 "+a" → "a"、"*a" → "a"）
            if (temp.StartsWith("+") || temp.StartsWith("-") || temp.StartsWith("*") || temp.StartsWith("/"))
                temp = temp.Substring(1);

            return temp;
        }





        #region 测试使用
        public static KMOJacFile GetKMOJacData(KMOJacFile kmoJacFile, int jacBarNum, List<int> basicWidths, int totalBmpHeight, int jacOutRow)
        {
            byte[] encrybytes = Convert.FromBase64String(kmoJacFile.JacInfo.data);
            List<byte>[] jacByteDatas = new List<byte>[6];      //最多支持6个不同的贾卡块  每个针位数据是1bit
            List<byte> jacRowDatas = new List<byte>();       //最多支持6个不同的贾卡块  取出每一位的数据，每个针位数据是1byte
            List<byte> jacAllByteDatas = new List<byte>();      //最多支持6个不同的贾卡块  每个针位数据是1bit
            List<byte> jacAllRowDatas = new List<byte>();       //最多支持6个不同的贾卡块  取出每一位的数据，每个针位数据是1byte
            List<List<(int, int)>>[] colorDatas = new List<List<(int, int)>>[3];        //最多三贾卡  色块数据            //List<int>[] tmparray_colorDatas = new List<int>[3];        //最多三贾卡  色块数据
            List<(int, int)> jacSize = new List<(int ptnWidth, int ptnHeight)>();
            List<int> jacByteDataWidth = new List<int>();       //各贾卡花宽字节数
            bool debugFlag = false;
            List<int> printY = new List<int>();
            int jacByteDataLength = 0;
            int byteDataOffset = 0;

            try
            {
                for (int i = 0; i < jacBarNum; i++)
                    colorDatas[i] = new List<List<(int, int)>>();

                // 【stride 对齐 2026-12-08】KMO 写侧 zeilenlaenge 在 L1676-1679 已改为「连续打包」(⌈Σbw_k/8⌉)，
                // 但本函数仍按「分块 ceiling 求和」算 jacByteDataLength，两者在多块且各块 bw 非 8 整除时严格不等：
                // 头算得大→ExtractJacByteDatas 按头步进 encrybytes 时越界(实测 basicWidths={20,20}、rowHeight=10：
                // 头 6B/行、真 5B/行，第 8 行 j=2 命中 IndexOutOfRange，与 .zk 侧 L14485 同病同根)。
                // 与 KMO 写侧同口径：先累加针位数，再统一向上取整到字节。jacByteDataWidth 保留分块列表
                // 只为兼容历史引用，实际行距不再从它累加。
                int sumPinWidth = 0;
                for (int k = 0; k < kmoJacFile.JacExt.numOfExtend; k++)
                {
                    jacSize.Add((basicWidths[k], totalBmpHeight * 2));  //横列数固定是bmp高度的2倍
                    if (basicWidths[k] % 8 != 0)
                    {
                        jacByteDataWidth.Add(basicWidths[k] / 8 + 1);
                    }
                    else
                    {
                        jacByteDataWidth.Add(basicWidths[k] / 8);
                    }
                    sumPinWidth += basicWidths[k];
                }
                jacByteDataLength = (sumPinWidth + 7) / 8;   //连续打包行距，与写侧 zeilenlaenge 一致
                // 【历史档兼容】若老 KMO 实际落盘仍为分块 stride，使 encrybytes 长度能整除 rowHeight，
                // 则以反推值为准；仅在“分块 stride 上于连续 stride、且不大于 sumPinWidth+7”时上推，避免误伤。
                if (encrybytes != null && encrybytes.Length > 0 && kmoJacFile.JacInfo.rowHeight > 0
                    && encrybytes.Length % kmoJacFile.JacInfo.rowHeight == 0)
                {
                    int realStride = encrybytes.Length / kmoJacFile.JacInfo.rowHeight;
                    if (realStride > 0 && realStride != jacByteDataLength
                        && realStride <= sumPinWidth + 7)
                        jacByteDataLength = realStride;
                }
                ExtractJacByteDatas(kmoJacFile, encrybytes, jacAllByteDatas, jacAllRowDatas, jacByteDataLength);

                for (int k = 0; k < kmoJacFile.JacExt.numOfExtend; k++)
                {
                    jacByteDatas[k] = new List<byte>();
                    jacRowDatas = new List<byte>();
                    int totalRows = kmoJacFile.JacInfo.rowHeight;
                    int width = basicWidths[k];
                    int totalCount = totalRows * width;
                    // 预先分配数组（线程安全，超级快）
                    byte[] tempArray = new byte[totalCount];

                    Parallel.For(0, totalRows, i =>
                    {
                        int start = i * jacByteDataLength * 8 + byteDataOffset;
                        int destStart = i * width;

                        for (int j = 0; j < width; j++)
                        {
                            tempArray[destStart + j] = jacAllRowDatas[start + j];
                        }
                    });
                    jacRowDatas.AddRange(tempArray);
                    ProcessJacRowData(kmoJacFile, jacOutRow, basicWidths, k, jacBarNum, jacRowDatas, colorDatas, debugFlag, printY);
                    //byteDataOffset += jacByteDataWidth[k] * 8;
                    byteDataOffset += width ;
                }
                kmoJacFile.JacInfo.jacSize = jacSize;
                kmoJacFile.JacInfo.colorDatas = colorDatas;
            }
            catch (Exception ex)
            {
                Log.Error(ex, (String)Application.Current.FindResource("ExError"));
                MessageBox.Show((string)Application.Current.FindResource("ErrImport"), (string)Application.Current.FindResource("Prompt"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return kmoJacFile;
        }
        /// <summary>
        /// 将byte[] encrybytes(存放不同block的贾卡数据)转换为H/T -> 0/1 值的List<byte>[] jacRowDatas
        /// </summary>
        /// <param name="kmoJacFile"></param>
        /// <param name="encrybytes"></param>
        /// <param name="jacAllByteDatas"></param>
        /// <param name="jacAllRowDatas">贾卡block序号</param>
        /// <param name="jacByteDataLength"></param>
        public static void ExtractJacByteDatas(KMOJacFile kmoJacFile, byte[] encrybytes, List<byte> jacAllByteDatas,
            List<byte> jacAllRowDatas, int jacByteDataLength)
        {
            for (int i = 0; i < kmoJacFile.JacInfo.rowHeight; i++)
            {
                for (int j = 0; j < jacByteDataLength; j++)
                {
                    jacAllByteDatas.Add(encrybytes[i * jacByteDataLength + j]);
                    for (int x = 8; x > 0; x--)
                        jacAllRowDatas.Add(Convert.ToByte((jacAllByteDatas[jacByteDataLength * i + j] & (1 << x - 1)) >> (x - 1)));
                }
            }
        }

        public static void ProcessJacRowData(KMOJacFile kmoJacFile, int jacOutRow, List<int> basicWidths, int jacBlockItem,
            int jacBarNum, List<byte> jacRowDatas, List<List<(int, int)>>[] colorDatas, bool debugFlag, List<int> printY)
        {
            List<(int, int)> array_colorDatas = new List<(int, int)>();
            List<(int, int)>[] tmparray_colorDatas = new List<(int, int)>[jacBarNum];

            for (int i = 0; i < jacBarNum; i++)
                tmparray_colorDatas[i] = new List<(int, int)>();

            try
            {
                for (int i = 0; i < kmoJacFile.JacInfo.rowHeight; i++)
                {
                    if ((i + 1) % jacOutRow == 0)
                    {
                        for (int jacIndex = 0; jacIndex < jacBarNum; jacIndex++)
                        {
                            array_colorDatas = ProcessJacRowData_KMO(jacRowDatas, jacOutRow, jacBarNum, i, jacIndex,
                                debugFlag, printY, basicWidths[jacBlockItem]);
                            tmparray_colorDatas[jacIndex].InsertRange(0, array_colorDatas);
                            array_colorDatas.Clear();
                        }
                    }
                }
                for (int i = 0; i < jacBarNum; i++)
                    colorDatas[i].Add(tmparray_colorDatas[i]);
            }
            catch (Exception ex)
            {
                Log.Error(ex, (String)Application.Current.FindResource("ExError"));
                MessageBox.Show((string)Application.Current.FindResource("ErrImport"), (string)Application.Current.FindResource("Prompt"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 将List<byte> jacRowDatas 0/1 值以jacOutRow一组获得jacOffset和colorValue，以及List<(int, int)>array_colorDatas
        /// </summary>
        /// <param name="jacRowDatas"></param>
        /// <param name="jacOutRow"></param>
        /// <param name="jacBarNum"></param>
        /// <param name="rowIndex"></param>
        /// <param name="jacIndex"></param>
        /// <param name="debugFlag"></param>
        /// <param name="printY"></param>
        /// <param name="jacWidth"></param>
        /// <returns></returns>
        private static List<(int, int)> ProcessJacRowData_KMO(List<byte> jacRowDatas, int jacOutRow, int jacBarNum, int rowIndex,
            int jacIndex, bool debugFlag, List<int> printY, int jacWidth)
        {
            {
                // 预先创建好结果数组（线程安全写入）
                (int, int)[] resultArray = new (int, int)[jacWidth];
                Parallel.For(0, jacWidth, j =>
                {
                    if (j % jacBarNum == jacIndex)
                    {
                        int jacOffset = CalculateYValue_KMO(jacRowDatas, jacOutRow, rowIndex, jacWidth, j);
                        int colorValue = GetColorValue(jacOffset, jacOutRow);
                        resultArray[j] = (colorValue, jacOffset);
                    }
                });

                // 最后把有效数据转成 List（单线程，极快）
                List<(int, int)> array_colorDatas = new List<(int, int)>();
                for (int j = 0; j < jacWidth; j++)
                {
                    if (j % jacBarNum == jacIndex)
                    {
                        array_colorDatas.Add(resultArray[j]);
                    }
                }
                // Debug 输出（保持不变）
                if (debugFlag)
                {
                    for (int j = 0; j < jacWidth; j++)
                    {
                        if (j % jacBarNum == jacIndex)
                        {
                            var val = resultArray[j];
                            if (!printY.Contains(val.Item2))
                            {
                                printY.Add(val.Item2);
                                System.Diagnostics.Debug.WriteLine($"jacOffset={val.Item2}");
                                System.Diagnostics.Debug.WriteLine($"colorValue={val.Item1}");
                            }
                        }
                    }
                }
                return array_colorDatas;
            }
        }
        private static int CalculateYValue_KMO(List<byte> jacRowDatas, int jacOutRow, int rowIndex, int jacWidth, int j)
        {
            int y = 0;
            for (int i = 0; i < jacOutRow; i++)
            {
                y |= jacRowDatas[(rowIndex - (jacOutRow - i - 1)) * jacWidth + j] << (jacOutRow - i - 1);
            }
            return y;
        }
        // 缓存表：存储已分配的 (y, jacOutRow) 对应的 colorValue 
        private static readonly ConcurrentDictionary<(int row, int y), int> _colorMap = new ConcurrentDictionary<(int row, int y), int>();
        // 预定义颜色集合（根据原有 switch-case 提取）
        private static readonly HashSet<int> _reservedColors = new HashSet<int>() { 1, 2, 3, 4, 8, 9, 12, 17, 18 };
        private static readonly Dictionary<int, Dictionary<int, int>> ColorValueMap = new Dictionary<int, Dictionary<int, int>>
            {
                { 2, new Dictionary<int, int> { { 0, 8 }, { 1, 12 }, { 2, 1 }, { 3, 4 } } },
                { 4, new Dictionary<int, int> { { 0, 8 }, { 3, 12 }, { 12, 1 }, { 15, 4 } } },
                { 8, new Dictionary<int, int> { { 243, 1 }, { 255, 4 }, { 63, 12 }, { 0, 8 } } }
            };
        // 辅助方法：根据 y 值获取颜色值
        private static int GetColorValue(int y, int jacOutRow)
        {
            if (ColorValueMap.TryGetValue(jacOutRow, out var map) && map.TryGetValue(y, out int color))
            {
                return color;
            }

            var key = (jacOutRow, y);
            return _colorMap.GetOrAdd(key, k =>
            {
                int seed = (k.row << 16) | k.y;
                Random rand = new Random(seed);
                do
                {
                    color = rand.Next(1, 63);
                } while (_reservedColors.Contains(color));
                return color;
            });
        }
        #endregion




    }

    #region 文件注册
    /// <summary>
    /// 文件类型注册信息
    /// </summary>
    public class FileTypeRegInfo
    {
        /// <summary>  
        /// 扩展名  
        /// </summary>  
        public string ExtendName;  //".osf"  
        /// <summary>  
        /// 说明  
        /// </summary>  
        public string Description; //"OpenSelfFile项目文件"  
        /// <summary>  
        /// 关联的图标  
        /// </summary>  
        public string IconPath;
        /// <summary>  
        /// 应用程序  
        /// </summary>  
        public string ExePath;

        public FileTypeRegInfo()
        {
        }
        public FileTypeRegInfo(string extendName)
        {
            this.ExtendName = extendName;
        }
    }

    /// <summary>  
    /// 注册自定义的文件类型。  
    /// </summary>  
    public class FileTypeRegister
    {
        /// <summary>  
        /// 使文件类型与对应的图标及应用程序关联起来
        /// </summary>          
        public static void RegisterFileType(FileTypeRegInfo regInfo)
        {
            if (FileTypeRegistered(regInfo.ExtendName))
            {
                return;
            }

            //HKEY_CLASSES_ROOT/.osf
            RegistryKey fileTypeKey = Registry.ClassesRoot.CreateSubKey(regInfo.ExtendName);
            string relationName = regInfo.ExtendName.Substring(1,
                                                               regInfo.ExtendName.Length - 1).ToUpper() + "_FileType";
            fileTypeKey.SetValue("", relationName);
            fileTypeKey.Close();

            //HKEY_CLASSES_ROOT/OSF_FileType
            RegistryKey relationKey = Registry.ClassesRoot.CreateSubKey(relationName);
            relationKey.SetValue("", regInfo.Description);

            //HKEY_CLASSES_ROOT/OSF_FileType/Shell/DefaultIcon
            RegistryKey iconKey = relationKey.CreateSubKey("DefaultIcon");
            iconKey.SetValue("", regInfo.IconPath);

            //HKEY_CLASSES_ROOT/OSF_FileType/Shell
            RegistryKey shellKey = relationKey.CreateSubKey("Shell");

            //HKEY_CLASSES_ROOT/OSF_FileType/Shell/Open
            RegistryKey openKey = shellKey.CreateSubKey("Open");

            //HKEY_CLASSES_ROOT/OSF_FileType/Shell/Open/Command
            RegistryKey commandKey = openKey.CreateSubKey("Command");
            commandKey.SetValue("", regInfo.ExePath + " %1"); // " %1"表示将被双击的文件的路径传给目标应用程序
            relationKey.Close();
        }

        /// <summary>
        /// 更新指定文件类型关联信息
        /// </summary>
        public static bool UpdateFileTypeRegInfo(FileTypeRegInfo regInfo)
        {
            if (!FileTypeRegistered(regInfo.ExtendName))
            {
                return false;
            }

            string extendName = regInfo.ExtendName;
            string relationName = extendName.Substring(1, extendName.Length - 1).ToUpper() + "_FileType";
            RegistryKey relationKey = Registry.ClassesRoot.OpenSubKey(relationName, true);
            relationKey.SetValue("", regInfo.Description);
            RegistryKey iconKey = relationKey.OpenSubKey("DefaultIcon", true);
            iconKey.SetValue("", regInfo.IconPath);
            RegistryKey shellKey = relationKey.OpenSubKey("Shell");
            RegistryKey openKey = shellKey.OpenSubKey("Open");
            RegistryKey commandKey = openKey.OpenSubKey("Command", true);
            commandKey.SetValue("", regInfo.ExePath + " %1");
            relationKey.Close();
            return true;
        }

        /// <summary>  
        /// 获取指定文件类型关联信息  
        /// </summary>          
        public static FileTypeRegInfo GetFileTypeRegInfo(string extendName)
        {
            if (!FileTypeRegistered(extendName))
            {
                return null;
            }
            FileTypeRegInfo regInfo = new FileTypeRegInfo(extendName);

            string relationName = extendName.Substring(1, extendName.Length - 1).ToUpper() + "_FileType";
            RegistryKey relationKey = Registry.ClassesRoot.OpenSubKey(relationName);
            regInfo.Description = relationKey.GetValue("").ToString();
            RegistryKey iconKey = relationKey.OpenSubKey("DefaultIcon");
            regInfo.IconPath = iconKey.GetValue("").ToString();
            RegistryKey shellKey = relationKey.OpenSubKey("Shell");
            RegistryKey openKey = shellKey.OpenSubKey("Open");
            RegistryKey commandKey = openKey.OpenSubKey("Command");
            string temp = commandKey.GetValue("").ToString();
            regInfo.ExePath = temp.Substring(0, temp.Length - 3);
            return regInfo;
        }

        /// <summary>  
        /// 指定文件类型是否已经注册  
        /// </summary>          
        public static bool FileTypeRegistered(string extendName)
        {
            RegistryKey softwareKey = Registry.ClassesRoot.OpenSubKey(extendName);
            if (softwareKey != null)
            {
                return true;
            }
            return false;
        }
    }
    #endregion

}

