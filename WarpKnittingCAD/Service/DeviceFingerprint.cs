using System;

namespace WarpKnittingCAD.Service
{
    /// <summary>
    /// 设备指纹采集（CPU ProcessorId + 主板序列号 + 系统/主板 BIOS UUID -> SHA256 哈希）。
    /// WMI 查询进程级只做一次（EnsureCollect），原始值同时供哈希计算与明文上报复用，
    /// 避免每次心跳都重新走一遍 WMI。
    /// </summary>
    internal static class DeviceFingerprint
    {
        private static readonly object _collectLock = new object();

        // WMI 原始值：查不到时为空串（与 GetWmiValue 的历史返回口径一致，勿改成 "unknown"，
        // 否则会改变 GetMachineHash 的入参从而改变已有设备的哈希值）
        private static string _cpuIdRaw = "";
        private static string _boardSnRaw = "";
        // 系统 UUID（Win32_ComputerSystemProduct.UUID，即 SMBIOS 里的 BIOS 唯一号），已归一化；
        // 取不到、或为出厂占位值时为空串，含义是“本次不掺入”，与旧口径保持一致。
        private static string _uuidRaw = "";
        // WMI 查询本身抛异常时为 true：此时哈希沿用历史行为返回 "unknown"
        private static bool _collectFailed;
        private static bool _collected;

        private static string _cachedHash;

        /// <summary>
        /// 归一化系统 UUID：参与哈希计算，但不单独明文上报。下面这些是 SMBIOS 里的常见占位/无效值：
        /// 全 0、全 F，AMI 出厂默认号（大量杂牌板与虚拟机共用同一个），以及台式机主板常见的未写入文本。
        /// 它们无法区分机器，掺进去只会让哈希多一个常量段，不如当没取到。
        /// </summary>
        private static string NormalizeUuid(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string v = raw.Trim().ToUpperInvariant();
            if (v == "03000200-0400-0500-0006-00070009000A"      // AMI/VirtualBox 出厂默认
                || v == "FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF"   // 未写入
                || v == "00000000-0000-0000-0000-000000000000"   // 未写入
                || v.StartsWith("TO BE FILLED")                   // 部分主板（华硕/微星）出厂文本
                || v.StartsWith("NOT AVAILABLE")
                || v.StartsWith("SYSTEM SERIAL NUMBER"))
                return "";
            return v;
        }

        /// <summary>
        /// 获取设备指纹（SHA256(CPU ProcessorId + BaseBoard SerialNumber + CSProduct UUID)）
        /// 结果缓存，只在首次调用时采集
        /// 口径变更说明（本次加了 UUID 段）：所有机器的 machineHash 都会变，
        /// 后台若按 machineHash 建过设备档案/做过绑定，需按新口径重算或改用 lockSn 关联；
        /// 取不到 UUID（或为占位值）时第三段为空串，哈希退化为旧的两段入参，新旧机器不至于分成两套算法。
        /// 为什么加：实测一批机器 boardSn=MB-1234567890（主板出厂占位），而 cpuId 只到 CPU 型号粒度，
        /// 同型号机器的 machineHash 会完全相同，后台无法区分同一型号的两台设备。
        /// </summary>
        public static string GetMachineHash()
        {
            if (_cachedHash != null) return _cachedHash;
            EnsureCollect();
            if (_collectFailed)
            {
                _cachedHash = "unknown";
                return _cachedHash;
            }
            try
            {
                string raw = _cpuIdRaw + "|" + _boardSnRaw + "|" + _uuidRaw;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(raw));
                    _cachedHash = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "[DeviceFingerprint] Failed to get machine hash");
                _cachedHash = "unknown";
            }
            return _cachedHash;
        }

        /// <summary>
        /// CPU ProcessorId 明文（Win32_Processor.ProcessorId）。查询失败或查不到时返回 "unknown"。
        /// </summary>
        public static string GetCpuId()
        {
            EnsureCollect();
            return string.IsNullOrEmpty(_cpuIdRaw) ? "unknown" : _cpuIdRaw;
        }

        /// <summary>
        /// 主板序列号明文（Win32_BaseBoard.SerialNumber）。查询失败或查不到时返回 "unknown"。
        /// </summary>
        public static string GetBoardSerial()
        {
            EnsureCollect();
            return string.IsNullOrEmpty(_boardSnRaw) ? "unknown" : _boardSnRaw;
        }

        /// <summary>
        /// 进程级只采集一次 WMI；异常只记 Warning 并标记失败，绝不向上抛（遥测不得影响业务）。
        /// </summary>
        private static void EnsureCollect()
        {
            if (_collected) return;
            lock (_collectLock)
            {
                if (_collected) return;
                try
                {
                    _cpuIdRaw = GetWmiValue("Win32_Processor", "ProcessorId");
                    _boardSnRaw = GetWmiValue("Win32_BaseBoard", "SerialNumber");
                    _uuidRaw = NormalizeUuid(GetWmiValue("Win32_ComputerSystemProduct", "UUID"));
                    //只记脱敏前缀：这一行的用途仅是分辨“取到没有、是不是 MB-1234567890 这类出厂占位”，
                    //明文 CPU ID/主板 SN/UUID 属于能关联到具体机器的信息，而日志文件会被拷走排查，故不落明文。
                    Serilog.Log.Debug("[DeviceFingerprint] Collected cpuId={CpuId} boardSn={BoardSn} uuid={Uuid}",
                        MaskId(_cpuIdRaw), MaskId(_boardSnRaw), MaskId(_uuidRaw));
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "[DeviceFingerprint] Failed to collect WMI hardware ids");
                    _cpuIdRaw = "";
                    _boardSnRaw = "";
                    _uuidRaw = "";
                    _collectFailed = true;
                }
                _collected = true;
            }
        }

        /// <summary>
        /// 日志脱敏：保留前缀用于判读占位值（"MB-…" 出厂 SN、"TO BE F…" 未写入等），其余以 *** 代替；空值记 "(empty)"。
        /// 只用于写日志，绝不参与哈希或上报。
        /// </summary>
        private static string MaskId(string s)
        {
            if (string.IsNullOrEmpty(s)) return "(empty)";
            return (s.Length <= 6 ? s.Substring(0, 1) : s.Substring(0, 6)) + "***";
        }

        private static string GetWmiValue(string wmiClass, string propertyName)
        {
            // 【修 STA 死锁】System.Management 的枚举在 WPF 的 STA UI 线程上会因内部 Thread.Join 泵消息而死锁
            // （实测启动卡死栈：OnStartup→GetMachineHash→GetWmiValue→ManagementObjectSearcher.Get→Thread.Join→
            //  DispatcherSynchronizationContext.Wait，UI 线程被冻住、主窗口建不出来）。
            // 把查询丢到线程池(MTA)线程执行：那里没有 DispatcherSynchronizationContext，Join 退化为纯内核等待，
            // 死锁消失；再加超时兜底，即使某个 WMI provider 真无响应也只有限等待，绝不冻住启动。
            // 语义不变：查不到/超时返回空串；查询内部异常仍向上抛，交由 EnsureCollect 统一置 _collectFailed。
            string value = "";
            var worker = System.Threading.Tasks.Task.Run(() =>
            {
                using (var searcher = new System.Management.ManagementObjectSearcher($"SELECT {propertyName} FROM {wmiClass}"))
                {
                    foreach (var obj in searcher.Get())
                    {
                        var val = obj[propertyName]?.ToString();
                        if (!string.IsNullOrEmpty(val)) { value = val; break; }
                    }
                }
            });
            if (!worker.Wait(TimeSpan.FromSeconds(3)))
            {
                Serilog.Log.Warning("[DeviceFingerprint] WMI query timeout: {0}.{1}", wmiClass, propertyName);
                return "";
            }
            return value;
        }
    }
}
