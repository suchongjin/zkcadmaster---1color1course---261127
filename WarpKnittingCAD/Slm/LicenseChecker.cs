using System;

namespace WarpKnittingCAD
{
    public enum Feature : uint
    {
        J3  = 1 << 0,   // bit0: 0=J2, 1=J3
        SGW = 1 << 1,   // bit1: 三工位
        SS  = 1 << 2,   // bit2: 单丝送经
        MB  = 1 << 3,   // bit3: 花梳
    }

    public static class LicenseChecker
    {
        private const uint ERR_USER_DATA_TOO_SMALL = 0xFFFF0001;
        private const uint ERR_NOT_AUTHORIZED      = 0xFFFF0002;

        private static uint _licenseMask;
        private static bool _initialized;

        /// <summary>
        /// 启动校验：init → find → login → 读掩码。
        /// 返回 SSErrCode.SS_OK 表示通过，否则程序应退出。
        /// </summary>
        public static uint Startup()
        {
            uint ret;

            ret = SlmProcess.Init();
            if (ret != SSErrCode.SS_OK) return ret;

            ret = SlmProcess.Find_license();
            if (ret != SSErrCode.SS_OK) return ret;

            ret = SlmProcess.Login();
            if (ret != SSErrCode.SS_OK) return ret;

            SlmProcess.SyncLockSn();

            ret = ReadMask(out _licenseMask);
            if (ret != SSErrCode.SS_OK) return ret;

            _initialized = true;
            return SSErrCode.SS_OK;
        }

        /// <summary>
        /// 从 ROM 只读区前 4 字节读取 LICENSE_ID 位掩码。
        /// ROM 区由威帝开发者管理工具在发狗时写入，运行时只读。
        /// </summary>
        private static uint ReadMask(out uint mask)
        {
            mask = 0;

            uint dataSize = 0;
            uint ret = SlmRuntime.slm_user_data_getsize(
                SlmProcess.Handle, LIC_USER_DATA_TYPE.ROM, ref dataSize);
            if (ret != SSErrCode.SS_OK) return ret;
            if (dataSize < 4) return ERR_USER_DATA_TOO_SMALL;

            byte[] buf = new byte[dataSize];
            ret = SlmRuntime.slm_user_data_read(
                SlmProcess.Handle, LIC_USER_DATA_TYPE.ROM, buf, 0, dataSize);
            if (ret != SSErrCode.SS_OK) return ret;

            if (buf[0] == 0 && buf[1] == 0 && buf[2] == 0 && buf[3] == 0)
                return ERR_NOT_AUTHORIZED;

            mask = BitConverter.ToUInt32(buf, 0);
            return SSErrCode.SS_OK;
        }

        public static bool Has(Feature f)
            => _initialized && (_licenseMask & (uint)f) != 0;

        public static void MarkInvalid()
        {
            _initialized = false;
        }

        public static void Shutdown()
        {
            SlmProcess.Logout();
            SlmProcess.Cleanup();
            _initialized = false;
        }
    }
}
