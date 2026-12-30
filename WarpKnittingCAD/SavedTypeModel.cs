//之前的保存类型

namespace WarpKnittingCAD
{
    #region 常量
    /// <summary>
    /// 针床类型常量
    /// </summary>
    public class Global_BTYPE
    {
        public const int BTYPE_SNB = 1;         //单针床
        public const int BTYPE_DNB = 2;         //双针床
    }
    /// <summary>
    /// 出厂模板机型名单：OpenFile 在库里查不到机型名时、按“针床数 × 贾卡把数”直接拼名去取的那六台
    ///（见 OpenFile.btnOK_Click 的 RSJ5/1·RDPJ5/1 / RSJ6/2·RDPJ6/2 / RSJ7/3·RDPJ7/3 分支）。
    /// 它们属系统资产而不是用户数据：删掉或改名都会让对应工艺按名查机型落空、拿到空机型。
    /// 【名单只此一份】机型参数页的禁删/禁改名/禁删梳栉与 OpenFile 的兜底全部走 MachineData.IsTemplate，
    /// 不再在任何一处内联机名字面量——原先六个名字内联在 DeleteMachine_Click 里，别处要判同一件事只能再抄一份。
    /// </summary>
    public class Global_TemplateMachine
    {
        public static readonly string[] NAMES = new[] { "RSJ5/1", "RDPJ5/1", "RSJ6/2", "RDPJ6/2", "RSJ7/3", "RDPJ7/3" };

        /// <summary>
        /// 是否出厂模板机型。机名是程序标识、不是用户文本，故走 Array.IndexOf 的 Ordinal 比较，不让区域排序规则参与判定。
        /// </summary>
        public static bool IsTemplate(string machineName)
        {
            return machineName != null && System.Array.IndexOf(NAMES, machineName) >= 0;
        }

        /// <summary>
        /// 机名是否已被出厂模板占用（改名/新建一律不许用）。
        /// 与 IsTemplate 各管一个判据、必须分开：
        /// IsTemplate 判“这台就是模板本身”（据此把该行只读、禁删、禁删梳栉），须精确到出厂写法——
        /// 若把它放宽到不区分大小写，库里历史遗留的 rsj5/1 会被当成模板锁死：名字格只读、又删不掉，连改名自救都没。
        /// 本方法判“这个名字已被模板占了”，所以大小写不同也算撞名；
        /// 堵在代码层而不是指望库层：SQLite 的 = 默认 BINARY 排序、区分大小写，按名查重抓不到小写变体。
        /// 比较前先 Trim：否则敲 “RSJ5/1 ”（带尾空格）就能绕过去。
        /// </summary>
        public static bool IsReservedName(string machineName)
        {
            if (machineName == null) return false;
            string name = machineName.Trim();
            foreach (string templateName in NAMES)
                if (System.String.Equals(templateName, name, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// 由机型名前缀推针床数：RDPJ* = 双针床、RSJ* = 单针床，其余返回 0（推不出）。
        /// 只在「库里查无此机 → 拿不到 MachineData.NeedleBedNum」时当兜底判据用，不是机型身份判据：
        /// 用户自建机型名是任意文本、不保证带这两个前缀；而设备侧（EAT）把双针床写成 RDPJ_6/2，
        /// 所以只比前缀、不比全名。大小写不敏感且先 Trim，口径与 IsReservedName 一致。
        /// </summary>
        public static int NeedleBedByName(string machineName)
        {
            if (machineName == null) return 0;
            string name = machineName.Trim();
            if (name.StartsWith("RDPJ", System.StringComparison.OrdinalIgnoreCase)) return Global_BTYPE.BTYPE_DNB;
            if (name.StartsWith("RSJ", System.StringComparison.OrdinalIgnoreCase)) return Global_BTYPE.BTYPE_SNB;
            return 0;
        }
    }
    /// <summary>
    /// 针类型常量
    /// </summary>
    public class Global_NTYPE
    {
        public const int NTYPE_EVEN = 0;        //偶数针
        public const int NTYPE_ODD = 1;         //奇数针
        public const int NTYPE_ALL = 2;         //全针
    }

    /// <summary>
    /// 工艺类型常量
    /// </summary>
    public class Global_PTYPE
    {
        public static int PTYPE_JK = 0;          //贾卡机
        public static int PTYPE_HS = 1;          //少梳机
        public static int PTYPE_COMB = 2;        //多梳机
    }

    public class Global_PTNMODEL
    {
        public static int PTNMODEL_MESH = 0;                    //网孔工艺模板
        public static int PTNMODEL_2COLOR_CUSTOM = 1;           //提点工艺模板
        public static int PTNMODEL_CROSS_PULL = 2;       		//对拉工艺模板 OPPOSING_PULL
        public static int PTNMODEL_THREE_WORKSTATION = 3;       //三工位工艺模板
    }

    public class Global_JACSET_1X2
    {
        public const int COLOR_8 = 0;
        public const int COLOR_12 = 1;
        public const int COLOR_1 = 2;
        public const int COLOR_4 = 3;
    }

    public class Global_JACSET_1X8
    {
        public const int COLOR_4 = 255;
        public const int COLOR_1 = 243;
        public const int COLOR_12 = 63;
        public const int COLOR_23 = 175;
        public const int COLOR_15 = 165;
        public const int COLOR_2 = 239;
        public const int COLOR_8 = 192;
    }

    public class Global_EXT
    {
        public const int DEFNUM_MC = 6;
        public const int DEFNUM_HY = 8;
        public const int DEFNUM_HSJ = 2;
        public const int DEFNUM_HDJ = 4;
    }
    public class Global_FTYPE
    {
        //public const int FILE_BMP = 1;
        public const int FILE_ZK = 1;
        public const int FILE_KMO = 2;
        public const int FILE_MC = 3;
        public const int FILE_DZC = 4;
        public const int FILE_SZC = 5;
        public const int FILE_3JAC = 6;
        public const int FILE_TXT = 7;
    }

    public class Global_CBTYPE
    {
        public const int COMB_GROUND = 0;           //地梳/间隔纱梳
        public const int COMB_CHENWEI_JB = 1;       //衬纬贾卡梳/成圈贾卡梳/压纱贾卡梳/浮纹贾卡梳/铺纬/毛圈梳/毛绒梳
        public const int COMB_CHENWEI_PB = 3;       //衬纬花梳
        public const int COMB_CHENGQUAN_PB = 4;     //成圈花梳/压纱花梳
    }

    //1-地梳  2-衬纬花梳  3-成圈花梳  4-压纱花梳  5-衬纬贾卡梳  6-成圈贾卡梳  7-压纱贾卡梳  8-浮纹贾卡梳  9-铺纬  10-毛圈梳  11-毛绒梳  12-间隔纱梳
    public class Global_MCBTYPE
    {
        public const int COMB_GROUND = 1;
        public const int COMB_CHENWEI_PB = 2;
        public const int COMB_CHENGQUAN_PB = 3;
        public const int COMB_YASHA_PB = 4;
        public const int COMB_CHENWEI_JB = 5;
        public const int COMB_CHENGQUAN_JB = 6;
        public const int COMB_YASHA_JB = 7;
        public const int COMB_FUWEN_JB = 8;
        public const int COMB_PUWEI = 9;
        public const int COMB_MAOQUAN = 10;
        public const int COMB_MAORONG = 11;
        public const int COMB_JIANGESHA = 12;
    }
    #endregion
}
