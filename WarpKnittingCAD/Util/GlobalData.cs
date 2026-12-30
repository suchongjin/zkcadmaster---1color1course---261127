using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;

namespace WarpKnittingCAD.Util
{
    public static class GlobalData
    {
        /// <summary>
        /// 所有程序集,获取指定程序集
        /// </summary>
        private static readonly List<string> FxAssemblies = new List<string> {
                                                            "ExtraFunc",
                                                        };

        static GlobalData()
        {
            var assemblys = FxAssemblies.Select(x => Assembly.Load(x)).ToList();
            var assembly = Assembly.GetEntryAssembly();

            List<Type> allTypes = new List<Type>();

            assemblys.ForEach(aAssembly =>
            {
                allTypes.AddRange(aAssembly.GetTypes());
            });
            allTypes.AddRange(assembly.GetTypes());
            FxAllTypes = allTypes;
        }

        public static uint CheckLock()
        {
            uint ret;

            byte[] input = GlobalData.DecryptPassWord.ToBytes();
            byte[] output = new byte[1024];
            uint outputLen = (uint)output.Length;

            ret = SlmRuntime.slm_execute_static(
                SlmProcess.Handle,
                GlobalData.Exfname,
                input,
                (uint) input.Length,
                output,
                (uint) output.Length,
                ref outputLen
                );

            return ret;
        }

        /// <summary>
        /// 框架所有自定义类
        /// </summary>
        public static readonly List<Type> FxAllTypes;

        /// <summary>
        /// 创建更新数据库数据表，为了快速启动，平时关闭掉
        /// </summary>
        public static bool OpDbModify { get; set; } = false;

        /// <summary>
        /// 数据库类型
        /// </summary>
        public static string DbType { get; set; } = null;

        /// <summary>
        /// 数据库路径
        /// </summary>
        public static string BaseDb { get; set; } = null;
        public static int WorkerId { get; set; } = 10;
        public static string Exfname { get; set; } = null;
        public static string DecryptPassWord { get; set; } = null;
        public static string ZkpZipPassword { get; set; } = null;
        public static string ZkpZipConfig { get; set; } = null;
        public static string ZkpZipProcess { get; set; } = null;
        public static string ZkZipPassword { get; set; } = null;
        public static string ZkZipConfig { get; set; } = null;
        public static string ZkZipProcess { get; set; } = null;

        /// <summary>
        /// .zk 非对称信封（Service\ZkKeyEnvelope.cs）的 RSA-2048 公钥 XML，来自 config.data 键 ZkPubKey。
        /// 用途：导出 .zk 时用它把每文件 session key||iv 包一层，写进 config.bin 的 TLV entry[0]。
        /// ZKCAD 自身打开 .zk **不需要它**（走 entry[1] 狗内 AES 那条）；
        /// 缺失/空串时 Step 6 的 WriteZKFileCore 会明确拒绝导出，防"未配公钥却静默写出废件"。
        /// 与同族 Zk* 字段一致默认 null（不是空串），调用方统一走 string.IsNullOrEmpty 判缺。
        /// </summary>
        public static string ZkPubKey { get; set; } = null;

        public static string KmoJacFileName { get; set; } = null;
        public static string KmoElFileName { get; set; } = null;
        public static string KmoKeyFileName { get; set; } = null;
    }
}
