using System.Text.Json.Serialization;

namespace WarpKnittingCAD.Service
{
    /// <summary>
    /// 遥测上报请求
    /// </summary>
    internal class TelemetryRequest
    {
        /// <summary>
        /// 客户端版本号
        /// </summary>
        [JsonPropertyName("clientVersion")]
        public string ClientVersion { get; set; }

        /// <summary>
        /// 发布渠道标识：standard / professional / jacquard / enterprise 等。
        /// 编译时由 CloudService.Channel 常量决定，服务端据此区分不同功能版本的安装包。
        /// </summary>
        [JsonPropertyName("channel")]
        public string Channel { get; set; }

        /// <summary>
        /// 加密锁序列号
        /// </summary>
        [JsonPropertyName("lockSn")]
        public string LockSn { get; set; }

        /// <summary>
        /// 用户 ID
        /// </summary>
        [JsonPropertyName("userId")]
        public int UserId { get; set; }

        /// <summary>
        /// 登录名
        /// </summary>
        [JsonPropertyName("loginName")]
        public string LoginName { get; set; }

        /// <summary>
        /// 设备指纹哈希
        /// </summary>
        [JsonPropertyName("machineHash")]
        public string MachineHash { get; set; }

        /// <summary>
        /// CPU ProcessorId 明文（数字证据用，查询失败为 "unknown"）
        /// </summary>
        [JsonPropertyName("cpuId")]
        public string CpuId { get; set; }

        /// <summary>
        /// 主板序列号明文（数字证据用，查询失败为 "unknown"）
        /// </summary>
        [JsonPropertyName("boardSerial")]
        public string BoardSerial { get; set; }

        /// <summary>
        /// 事件类型："startup" | "login" | "heartbeat" | "shutdown"
        /// </summary>
        [JsonPropertyName("eventType")]
        public string EventType { get; set; }

        /// <summary>
        /// 客户端时间戳
        /// </summary>
        [JsonPropertyName("clientTimestamp")]
        public string ClientTimestamp { get; set; }

        /// <summary>
        /// 签名
        /// </summary>
        [JsonPropertyName("signature")]
        public string Signature { get; set; }
    }

    /// <summary>
    /// 遥测响应
    /// </summary>
    internal class TelemetryResponse
    {
        /// <summary>
        /// 是否成功
        /// </summary>
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        /// <summary>
        /// 服务器时间
        /// </summary>
        [JsonPropertyName("serverTime")]
        public string ServerTime { get; set; }
    }

    /// <summary>
    /// 版本检查响应
    /// </summary>
    internal class VersionCheckResponse
    {
        /// <summary>
        /// 最新版本号
        /// </summary>
        [JsonPropertyName("latestVersion")]
        public string LatestVersion { get; set; }

        /// <summary>
        /// 发布说明
        /// </summary>
        [JsonPropertyName("releaseNotes")]
        public string ReleaseNotes { get; set; }

        /// <summary>
        /// 下载地址
        /// </summary>
        [JsonPropertyName("downloadUrl")]
        public string DownloadUrl { get; set; }

        /// <summary>
        /// 是否强制更新
        /// </summary>
        [JsonPropertyName("isForceUpdate")]
        public bool IsForceUpdate { get; set; }

        /// <summary>
        /// 发布日期
        /// </summary>
        [JsonPropertyName("publishDate")]
        public string PublishDate { get; set; }

        /// <summary>
        /// 更新包的 SHA256（小写十六进制），为空则客户端跳过哈希校验
        /// </summary>
        [JsonPropertyName("fileHash")]
        public string FileHash { get; set; }

        /// <summary>
        /// 更新包大小（字节），<=0 则客户端跳过大小校验
        /// </summary>
        [JsonPropertyName("fileSize")]
        public long FileSize { get; set; }
    }
}
