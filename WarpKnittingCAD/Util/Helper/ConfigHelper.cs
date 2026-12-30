using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Text;
using System.Windows;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// 配置文件帮助类
    /// </summary>
    public static class ConfigHelper
    {
        static ConfigHelper()
        {
            //获取开发者ID
            SlmProcess.Get_developer_id();

            uint ret;
            //软件启动时
            ret = SlmProcess.Init();
            if (ret != 0) throw new Exception($"Slminit Failure: {ret}");

            ret = SlmProcess.Login();
            if (ret != 0) throw new Exception($"Slmlogin Failure: {ret}");

            // 启动时主动同步锁序列号（回调仅拔插时触发，启动时锁已就位不补发）
            SlmProcess.SyncLockSn();

            EnsureInitialized();
        }


        public static void EnsureInitialized()
        {
            try
            {
                IConfiguration config = null;

                const string configFileName = "config.data";
                //锚定 exe 所在目录查找：双击 .zkp 关联启动时 CWD 是文档所在文件夹，
                //相对路径会找不到配置导致 _config 为 null，启动即抛 NullReferenceException
                string encryptedFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configFileName);
                if (!File.Exists(encryptedFile))
                    encryptedFile = configFileName;                       //兼容 CWD 即应用根目录的旧场景
                if (File.Exists(encryptedFile))
                {
                    byte[] encryptedBytes;
                    encryptedBytes = File.ReadAllBytes(encryptedFile);

                    //调用加密类解密
                    byte[] plainBytes = SlmProcess.Decrypt_data_AES(encryptedBytes);
                    //显示
                    string jsonStr = Encoding.UTF8.GetString(plainBytes);
                    jsonStr = TrimJsonTail(jsonStr);
                    //jsonStr = jsonStr.Replace("�", "");

                    byte[] cleanBytes = Encoding.UTF8.GetBytes(jsonStr);
                    //使用字节数组创建流并加载
                    using (var stream = new MemoryStream(cleanBytes))
                    {
                        var builder = new ConfigurationBuilder();
                        builder.AddJsonStream(stream);
                        config = builder.Build();
                    }
                    _config = config;
                }
            }
            catch
            {
                MessageBox.Show((string)Application.Current.FindResource("ConfigReadFailed"),
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        /// <summary>
        /// 清除文件末尾的乱码
        /// </summary>
        /// <param name="jsonStr"></param>
        /// <returns></returns>
        public static string TrimJsonTail(string jsonStr)
        {
            if (string.IsNullOrWhiteSpace(jsonStr))
                return jsonStr;

            // 倒序查找第一个 '}'
            int lastBraceIndex = jsonStr.LastIndexOf('}');

            if (lastBraceIndex == -1)
                return jsonStr; // 没找到大括号，原样返回

            // 截取从开头到最后一个 '}' 的部分（注意 LastIndexOf 不包含该字符本身，所以要 +1）
            return jsonStr.Substring(0, lastBraceIndex + 1);
        }

        private static IConfiguration _config { get; set; }

        /// <summary>
        /// 从AppSettings获取key的值
        /// </summary>
        /// <param name="key">key</param>
        /// <returns></returns>
        public static string GetValue(string key)
        {
            return _config[key];
        }

        /// <summary>
        /// 获取连接字符串
        /// </summary>
        /// <param name="nameOfCon">连接字符串名</param>
        /// <returns></returns>
        public static string GetConnectionString(string nameOfCon)
        {
            return _config.GetConnectionString(nameOfCon);
        }

        /// <summary>
        /// 读取工艺密码（config.data 顶层 PatternPassword 键，密文统一由 SLM AES 保护）。
        /// </summary>
        public static string GetPatternPassword()
        {
            return _config?["PatternPassword"];
        }

        /// <summary>
        /// 将工艺密码写入 config.data：读密文→解密→JObject 修改→AES 加密→写回→刷新缓存。
        /// 与 ConfigDataBaseWindow 的写回模式保持一致；成功返回 true，失败返回 false 由调用方提示。
        /// </summary>
        public static bool SavePatternPassword(string password)
        {
            try
            {
                string encryptedFilePath = Path.Combine(
                    AppDomain.CurrentDomain.RelativeSearchPath ?? AppDomain.CurrentDomain.BaseDirectory,
                    "config.data");
                if (!File.Exists(encryptedFilePath)) return false;

                byte[] plainBytes = SlmProcess.Decrypt_data_AES(File.ReadAllBytes(encryptedFilePath));
                string jsonStr = TrimJsonTail(Encoding.UTF8.GetString(plainBytes));
                var jObject = JObject.Parse(jsonStr);
                jObject["PatternPassword"] = password ?? string.Empty;

                byte[] newEncryptedBytes = SlmProcess.Encrypt_data_AES(
                    Encoding.UTF8.GetBytes(jObject.ToString(Formatting.Indented)));
                File.WriteAllBytes(encryptedFilePath, newEncryptedBytes);

                EnsureInitialized();   //刷新缓存，使 GetPatternPassword 立即可见新值
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
