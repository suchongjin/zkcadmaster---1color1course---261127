using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json.Linq;
using SLM_HANDLE_INDEX = System.UInt32;

namespace WarpKnittingCAD
{
    class SlmProcess
    {
        public const int DEVELOPER_ID_LENGTH = 8;
        public const int DEVICE_SN_LENGTH = 16;

        public static SLM_HANDLE_INDEX Handle = 0;

        // 回调事件需要定义为类成员变量，若定义在函数中，当函数执行完毕时对象被回收，当收到服务回调通知时程序会异常终止。
        // 回调通知生效的时间周期：slm_init - slm_cleanup 期间，当执行清理操作后回调函数将无法收到任何服务通知消息。
        private static callback pfn;

        //打印方式定义
        public static void WriteLineGreen(string s)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Debug.WriteLine(s);
            Console.ResetColor();
        }
        public static void WriteLineRed(string s)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Debug.WriteLine(s);
            Console.ResetColor();
        }
        public static void WriteLineYellow(string s)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Debug.WriteLine(s);
            Console.ResetColor();
        }
        public static byte[] StringToHex(string HexString)
        {
            byte[] returnBytes = new byte[HexString.Length / 2];
            for (int i = 0; i < returnBytes.Length; i++)
                returnBytes[i] = Convert.ToByte(HexString.Substring(i * 2, 2), 16);

            return returnBytes;
        }

        //回调函数信息提示
        public static uint Handle_service_msg(uint message, UIntPtr wparam, UIntPtr lparam)
        {
            uint ret = SSErrCode.SS_OK;
            string StrMsg = string.Empty;
            char[] szmsg = new char[1024];
            byte[] lock_sn_bytes = new byte[DEVICE_SN_LENGTH];
            string lock_sn = "";

            switch (message)
            {
                case SSDefine.SS_ANTI_INFORMATION:   // 信息提示
                    StrMsg = string.Format("SS_ANTI_INFORMATION is:0x{0:X8} wparam is %p", message, wparam);
                    WriteLineRed(StrMsg);
                    break;
                case SSDefine.SS_ANTI_WARNING:       // 警告
                    // 反调试检查。一旦发现如下消息，建议立即停止程序正常业务，防止程序被黑客调试。

                    switch ((uint)(wparam))
                    {
                        case SSDefine.SS_ANTI_PATCH_INJECT:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "注入", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                        case SSDefine.SS_ANTI_MODULE_INVALID:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "非法模块DLL", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                        case SSDefine.SS_ANTI_ATTACH_FOUND:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "附加调试", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                        case SSDefine.SS_ANTI_THREAD_INVALID:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "线程非法", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                        case SSDefine.SS_ANTI_THREAD_ERROR:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "线程错误", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                        case SSDefine.SS_ANTI_CRC_ERROR:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "内存模块 CRC 校验", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                        case SSDefine.SS_ANTI_DEBUGGER_FOUND:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "发现调试器", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                        default:
                            StrMsg = string.Format("信息类型=:0x{0:X8} 具体错误码= 0x{0:X8}", "其他未知错误", message, wparam);
                            WriteLineRed(StrMsg);
                            break;
                    }
                    break;
                case SSDefine.SS_ANTI_EXCEPTION:         // 异常
                    StrMsg = string.Format("SS_ANTI_EXCEPTION is :0x{0:X8} wparam is %p", message, wparam);
                    WriteLineRed(StrMsg); ;
                    break;
                case SSDefine.SS_ANTI_IDLE:              // 暂保留
                    StrMsg = string.Format("SS_ANTI_IDLE is :0x{0:X8} wparam is %p", message, wparam);
                    WriteLineRed(StrMsg);
                    break;
                case SSDefine.SS_MSG_SERVICE_START:      // 服务启动
                    StrMsg = string.Format("SS_MSG_SERVICE_START is :0x{0:X8} wparam is %p", message, wparam);
                    WriteLineRed(StrMsg);
                    break;
                case SSDefine.SS_MSG_SERVICE_STOP:       // 服务停止
                    StrMsg = string.Format("SS_MSG_SERVICE_STOP is :0x{0:X8} wparam is %p", message, wparam);
                    WriteLineRed(StrMsg);
                    break;
                case SSDefine.SS_MSG_LOCK_AVAILABLE:     // 锁可用（插入锁或SS启动时锁已初始化完成），wparam 代表锁号
                    // 锁插入消息，可以根据锁号查询锁内许可信息，实现自动登录软件等功能。
                    Marshal.Copy((IntPtr)(long)wparam, lock_sn_bytes, 0, DEVICE_SN_LENGTH);
                    lock_sn = BitConverter.ToString(lock_sn_bytes).Replace("-", "");
                    Service.CloudService.LockSn = lock_sn;      // 云端通讯：记录硬件锁序列号，供遥测上报使用

                    StrMsg = string.Format("{0},{1:x8}锁插入", DateTime.Now.ToString(), lock_sn);
                    WriteLineGreen(StrMsg);
                    Service.CloudService.ReportLockEvent("lock-insert");
                    break;
                case SSDefine.SS_MSG_LOCK_UNAVAILABLE:   // 锁无效（锁已拔出），wparam 代表锁号
                    // 锁拔出消息，对于只使用锁的应用程序，一旦加密锁拔出软件将无法继续使用，建议发现此消息提示用户保存数据，程序功能锁定等操作。
                    Marshal.Copy((IntPtr)(long)wparam, lock_sn_bytes, 0, DEVICE_SN_LENGTH);
                    lock_sn = BitConverter.ToString(lock_sn_bytes).Replace("-", "");

                    StrMsg = string.Format("{0},{1:x8}锁拔出", DateTime.Now.ToString(), lock_sn);
                    WriteLineRed(StrMsg);
                    Service.CloudService.ReportLockEvent("lock-remove");

                    LicenseChecker.MarkInvalid();
                    SlmProcess.Logout();
                    break;
            }
            // 输出格式化后的消息内容
            //printf("%s\n", szmsg);
            return ret;
        }

        /// <summary>
        /// 获取开发者id
        /// </summary>
        /// <returns></returns>
        public static uint Get_developer_id()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            // slm_get_developer_id
            byte[] developer_id = new byte[DEVELOPER_ID_LENGTH];
            ret = SlmRuntime.slm_get_developer_id(developer_id);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_get_developer_id Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                //WriteLineGreen("slm_get_developer_id Success!");

                // 将开发商ID转化为字符串
                string developerIDStr = BitConverter.ToString(developer_id).Replace("-", "");
                WriteLineYellow(developerIDStr);
            }

            return ret;
        }

        /// <summary>
        /// Runtime API 初始化函数，调用所有 Runtime API 必须先调用此函数进行初始化 
        /// </summary>
        /// <returns></returns>
        public static uint Init()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            //01. init
            ST_INIT_PARAM initPram = new ST_INIT_PARAM();
            initPram.version = SSDefine.SLM_CALLBACK_VERSION02;
            initPram.flag = SSDefine.SLM_INIT_FLAG_NOTIFY;
            pfn = new callback(Handle_service_msg);                     // 响应回调通知只有在 slm_init 后 slm_cleanup 之前有效。
            initPram.pfn = pfn;

            // 指定开发者ID的 API 密码。
            initPram.password = new byte[] { 0x51, 0xCD, 0x4B, 0xBA, 0x16, 0xB1, 0x70, 0x2C, 0xD8, 0x31, 0x1C, 0xEA, 0x23, 0xD0, 0x92, 0xDF};

            ret = SlmRuntime.slm_init(ref initPram);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("Slminit Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }

            return ret;
        }
        /// <summary>
        /// 获取开发者授权许可信息，包括developer_id,sn,type,host_name,...
        /// </summary>
        /// <returns></returns>
        public static uint Find_license()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            //02. find License
            IntPtr desc = IntPtr.Zero;
            ret = SlmRuntime.slm_find_license(1, INFO_FORMAT_TYPE.JSON, ref desc);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_find_license Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                string StrPrint = Marshal.PtrToStringAnsi(desc);
                WriteLineYellow(StrPrint);
                WriteLineGreen("SlmFindLicenseEasy Success!");
                SlmRuntime.slm_free(desc);
                if (ret != SSErrCode.SS_OK)
                {
                    StrMsg = string.Format("slm_free Failure:0x{0:X8}", ret);
                    WriteLineRed(StrMsg);
                }
            }

            return ret;
        }

        /// <summary>
        /// 安全登录许可,并且检查时间（是否到期或者是否早于开始时间）、次数、并发数是否归零，
        /// 如果有计数器，则永久性减少对应的计数器，对于网络锁则临时增加网络并发计数器。
        /// [out] slm_handle 返回登录之后许可句柄index值，0-256之间
        /// </summary>
        /// <returns></returns>
        public static uint Login()
        {
            uint ret = 0;
            string StrMsg = string.Empty;
            IntPtr a = IntPtr.Zero;

            //03. LOGIN
            ST_LOGIN_PARAM stLogin_param = new ST_LOGIN_PARAM();
            stLogin_param.size = (UInt32)Marshal.SizeOf(stLogin_param);

            // 指定登录的许可ID，Demo 设置登录0号许可，开发者正式使用时可根据需要调整此参数。
            stLogin_param.license_id = 0;

            // 指定登录许可ID的容器，Demo 设置为本地加密锁，开发者可根据需要调整此参数。
            stLogin_param.login_mode = SSDefine.SLM_LOGIN_MODE_LOCAL;

            ret = SlmRuntime.slm_login(ref stLogin_param, INFO_FORMAT_TYPE.STRUCT, ref Handle, a);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("Slm_Login Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }

            return ret;
        }

        public static uint Keep_alive()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            //04. KEEP ALIVE
            ret = SlmRuntime.slm_keep_alive(Handle);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("SlmKeepAliveEasy Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
                System.Diagnostics.Debug.Assert(true);
            }

            return ret;
        }

        /// <summary>
        /// 启动时主动查询锁序列号并同步到 CloudService.LockSn。
        /// SS_MSG_LOCK_AVAILABLE 回调仅在锁物理拔插时触发，启动时锁已就位不会补发，
        /// 因此 Login 成功后需主动查询 LOCK_INFO 获取设备序列号。
        /// 结果除控制台外同时写 Serilog：lockSn 是后台正版判定的唯一依据（它只看上报的 lockSn 在不在锁档案里），
        /// 只写 Debug/Console 的话，正式包里根本没控制台可看，上报字段就无从审计。
        /// 注意：本方法由 ProgramInitHelper.Init 在 App 构造期调用，那时 MainWindow 尚未构造、
        /// Serilog 还未配置（Log.Logger 为静默实现，写了不落盘也不抛），因此启动这一次只能到
        /// 日志里看 CloudService.OnAppStartupAsync 输出的 Startup context 快照；拔插回调那一次已配置，会正常落盘。
        /// </summary>
        public static void SyncLockSn()
        {
            try
            {
                IntPtr desc = IntPtr.Zero;
                uint ret = SlmRuntime.slm_get_info(Handle, INFO_TYPE.LOCK_INFO, INFO_FORMAT_TYPE.JSON, ref desc);
                if (ret != SSErrCode.SS_OK)
                {
                    WriteLineRed(string.Format("SyncLockSn slm_get_info Failure:0x{0:X8}", ret));
                    Serilog.Log.Warning("[SyncLockSn] slm_get_info 失败 0x{Ret:X8}，本次不上报锁序列号（遥测 lockSn 将为空）", ret);
                    return;
                }
                string json = Marshal.PtrToStringAnsi(desc);
                SlmRuntime.slm_free(desc);
                if (string.IsNullOrEmpty(json))
                {
                    Serilog.Log.Warning("[SyncLockSn] LOCK_INFO 返回空 JSON，未取到锁序列号");
                    return;
                }

                // 递归搜索 device_sn 或 sn 字段
                string sn = FindSnToken(JToken.Parse(json));
                if (!string.IsNullOrEmpty(sn))
                {
                    // 统一转大写：回调路径(BitConverter.ToString)产生的即大写，
                    // SLM 的 LOCK_INFO JSON 返回小写，归一化后避免同一把锁被判为两把
                    Service.CloudService.LockSn = sn.ToUpperInvariant();
                    WriteLineGreen("[SyncLockSn] LockSn synced: " + Service.CloudService.LockSn);
                    Serilog.Log.Information("[SyncLockSn] 锁序列号已同步：{LockSn}", Service.CloudService.LockSn);
                }
                else
                {
                    WriteLineRed("[SyncLockSn] device_sn/sn field not found in LOCK_INFO JSON");
                    Serilog.Log.Warning("[SyncLockSn] LOCK_INFO JSON 里没有 device_sn/sn 字段，遥测 lockSn 将为空");
                }
            }
            catch (Exception ex)
            {
                WriteLineRed("[SyncLockSn] Exception: " + ex.Message);
                Serilog.Log.Warning(ex, "[SyncLockSn] 查询锁序列号异常，遥测 lockSn 保持原值");
            }
        }

        private static string FindSnToken(JToken token)
        {
            if (token is JProperty prop)
            {
                if ((prop.Name == "lock_sn" || prop.Name == "device_sn" || prop.Name == "sn") && prop.Value.Type == JTokenType.String)
                {
                    var v = prop.Value.ToString();
                    if (!string.IsNullOrEmpty(v)) return v;
                }
                return FindSnToken(prop.Value);
            }
            if (token is JObject obj)
            {
                foreach (var p in obj.Properties())
                {
                    var r = FindSnToken(p);
                    if (r != null) return r;
                }
            }
            if (token is JArray arr)
            {
                foreach (var item in arr)
                {
                    var r = FindSnToken(item);
                    if (r != null) return r;
                }
            }
            return null;
        }

        public static uint Get_lock_info()
        {
            uint ret = 0;
            string StrMsg = string.Empty;
            IntPtr desc = IntPtr.Zero;

            //05. get_info
            //lock_info
            ret = SlmRuntime.slm_get_info(Handle, INFO_TYPE.LOCK_INFO, INFO_FORMAT_TYPE.JSON, ref desc);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_get_info(local_info) Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                string StrPrint = Marshal.PtrToStringAnsi(desc);
                WriteLineYellow(StrPrint);
                WriteLineGreen("slm_get_info(local_info) Success!");
                if (ret != SSErrCode.SS_OK)
                {
                    StrMsg = string.Format("slm_free Failure:0x{0:X8}", ret);
                    WriteLineRed(StrMsg);
                }
            }

            return ret;
        }

        public static uint Get_session_info()
        {
            uint ret = 0;
            string StrMsg = string.Empty;
            IntPtr desc = IntPtr.Zero;

            //05. get_info
            //session_info
            ret = SlmRuntime.slm_get_info(Handle, INFO_TYPE.SESSION_INFO, INFO_FORMAT_TYPE.JSON, ref desc);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_get_info(session_info) Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                string StrPrint = Marshal.PtrToStringAnsi(desc);
                WriteLineYellow(StrPrint);
                WriteLineGreen("slm_get_info(session_info) Success!");
                if (ret != SSErrCode.SS_OK)
                {
                    StrMsg = string.Format("slm_free Failure:0x{0:X8}", ret);
                    WriteLineRed(StrMsg);
                }
            }

            return ret;
        }

        public static uint Get_license_info()
        {
            uint ret = 0;
            string StrMsg = string.Empty;
            IntPtr desc = IntPtr.Zero;

            //05. get_info
            //license_info
            ret = SlmRuntime.slm_get_info(Handle, INFO_TYPE.LICENSE_INFO, INFO_FORMAT_TYPE.JSON, ref desc);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_get_info(license_info) Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                string StrPrint = Marshal.PtrToStringAnsi(desc);
                WriteLineYellow(StrPrint);
                WriteLineGreen("slm_get_info(license_info) Success!");
                if (ret != SSErrCode.SS_OK)
                {
                    StrMsg = string.Format("slm_free Failure:0x{0:X8}", ret);
                    WriteLineRed(StrMsg);
                }
            }

            return ret;
        }

        public static byte[] PadBytes(byte[] input, int blockSize = 16, byte padValue = 0x00)
        {
            int remainder = input.Length % blockSize;
            if (remainder == 0) 
                return (byte[])input.Clone(); // 无需补足时返回副本 

            int padCount = blockSize - remainder;
            byte[] result = new byte[input.Length + padCount];

            Array.Copy(input, result, input.Length);
            for (int i = input.Length; i < result.Length; i++)
            {
                result[i] = padValue; // 自定义填充值（默认0）
            }
            return result;
        }

        /// <summary>
        /// 07. slm_encrypt
        /// </summary>
        /// <param name="Data"></param>
        /// <returns></returns>
        public static byte[] Encrypt_data_AES(byte[] Data)
        {
            byte[] padded = PadBytes(Data, padValue: 0xFF); // 用0xFF填充 
            //padded.Length长度要16对齐
            byte[] EncryptData = new byte[padded.Length];

            //WriteLineYellow(string.Format("[Before the encryption DATA]:{0}", Data));
            //WriteLineYellow(string.Format("[Before the encryption DATA]:{0}", Data.ToString()));
            uint ret = SlmRuntime.slm_encrypt(Handle, padded, EncryptData, (uint)padded.Length);
            if (ret != SSErrCode.SS_OK)
            {
                string StrMsg = string.Format("slm_encrypt Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
                return null;
            }
            else
            {
                //WriteLineYellow(string.Format("[encrypted DATA]:{0}", ASCIIEncoding.Default.GetString(EncryptData)));
                WriteLineGreen("slm_encrypt Success!");
                return EncryptData;
            }
        }

        /// <summary>
        /// 08. slm_decrypt
        /// </summary>
        /// <param name="Data"></param>
        /// <returns></returns>
        public static byte[] Decrypt_data_AES(byte[] Data)
        {
            byte[] DecryptData = new byte[Data.Length];

            uint ret = SlmRuntime.slm_decrypt(Handle, Data, DecryptData, (uint)Data.Length);
            if (ret != SSErrCode.SS_OK)
            {
                string StrMsg = string.Format("slm_decrypt Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
                return null;
            }
            else
            {
                //WriteLineYellow(string.Format("[decrypted DATA]:{0}", ASCIIEncoding.Default.GetString(DecryptData)));
                WriteLineGreen("slm_decrypt Success!");
                return DecryptData;
            }
        }

        public static uint User_data_get_read_write()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            //09. 10. 11.  slm_user_data_getsize slm_user_data_read  slm_user_data_write
            //slm_user_data_getsize
            UInt32 dataSize = 0;
            ret = SlmRuntime.slm_user_data_getsize(Handle, LIC_USER_DATA_TYPE.RAW, ref dataSize);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_user_data_getsize Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                WriteLineGreen("slm_user_data_getsize Success!");
                if (dataSize > 0)
                {
                    //slm_user_data_read
                    byte[] readbuf = new byte[dataSize];
                    ret = SlmRuntime.slm_user_data_read(Handle, LIC_USER_DATA_TYPE.RAW, readbuf, 0, dataSize);
                    if (ret != SSErrCode.SS_OK)
                    {
                        StrMsg = string.Format("slm_user_data_read Failure:0x{0:X8}", ret);
                        WriteLineRed(StrMsg);
                    }
                    else
                    {
                        // 读写区需要在用开发者管理工具写许可的时候，设置读写区大小，此处做判断，如果读写区未初始化（数据全为0）则写入数据，否则输出内容
                        // 判断数据是否为空，空写入数据，否则输出内容
                        UInt32 flag = 0;
                        for (int i = 0; i < readbuf.Length; i++)
                        {
                            if (readbuf[i] == 0)
                                flag = 1;
                            else
                            {
                                flag = 2;
                                break;
                            }
                        }
                        if (flag == 1)
                        {
                            //slm_user_data_write
                            string buf = "";//输入要写入数据区内容
                            byte[] writebuf = System.Text.ASCIIEncoding.Default.GetBytes(buf);
                            ret = SlmRuntime.slm_user_data_write(Handle, writebuf, 0, (UInt32)buf.Length);
                            if (ret != SSErrCode.SS_OK)
                            {
                                StrMsg = string.Format("slm_user_data_write Failure:0x{0:X8}", ret);
                                WriteLineRed(StrMsg);
                            }
                            else
                            {
                                WriteLineYellow(string.Format("[Write RAW DATA]:{0}", writebuf));
                                WriteLineGreen("slm_user_data_write Success!");
                            }
                        }
                        else if (flag == 2)
                        {
                            WriteLineYellow(string.Format("[Read RAW DATA]:{0}", System.Text.ASCIIEncoding.Default.GetString(readbuf)));
                        }
                        WriteLineGreen("slm_user_data_read Success!");
                    }
                }
                else
                {
                    WriteLineYellow(string.Format("[No data area]:{0}", dataSize));
                }
            }

            return ret;
        }

        public static uint Logout()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            //17 slm_logout
            ret = SlmRuntime.slm_logout(Handle);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_logout Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                WriteLineGreen("slm_logout Success!");
            }

            return ret;
        }

        public static uint Get_version()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            //19. slm_get_version
            UInt32 api_version = 0;
            UInt32 ss_version = 0;
            ret = SlmRuntime.slm_get_version(ref api_version, ref ss_version);
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_get_version Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                StrMsg = string.Format("api_version :0x{0:X8},ss_version:0X{0:X8}", api_version, ss_version);
                WriteLineYellow(StrMsg);
                WriteLineGreen("slm_get_version Success!");
            }

            return ret;
        }

        public static uint Cleanup()
        {
            uint ret = 0;
            string StrMsg = string.Empty;

            //22. slm_cleanup
            ret = SlmRuntime.slm_cleanup();
            if (ret != SSErrCode.SS_OK)
            {
                StrMsg = string.Format("slm_cleanup Failure:0x{0:X8}", ret);
                WriteLineRed(StrMsg);
            }
            else
            {
                WriteLineGreen("slm_cleanup Success!");
            }

            return ret;
        }
    }
}
