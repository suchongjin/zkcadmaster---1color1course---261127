using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileSystemGlobbing.Internal;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SqlSugar;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

using System.Windows.Media;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;
using static Org.BouncyCastle.Math.EC.ECCurve;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// ConfigDataBaseWindow.xaml 的交互逻辑
    /// </summary>
    public partial class ConfigDataBaseWindow : Window, INotifyPropertyChanged
    {
        // 1. 定义绑定属性
        private string _ipAddress = "";
        public string IpAddress
        {
            get => _ipAddress;
            set
            {
                if (_ipAddress != value)
                {
                    _ipAddress = value;
                    OnPropertyChanged();
                    UpdateVisualState(value);
                }
            }
        }

        public ObservableCollection<string> IpSecList { get; set; } = new ObservableCollection<string>();
        //public bool IsUpdate = true;
        public ISqlSugarClient _db { get => DbHelper.Instance.Db; }

        public ConfigDataBaseWindow()
        {
            InitializeComponent();

            this.DataContext = this;
            IpComboBox.ItemsSource = IpSecList;
            // 初始化下拉列表项
            InitializeComboBox();
            if (GlobalData.OpDbModify)
            {
                BtnInitDb.Visibility = Visibility.Visible;
            }
        }

        private void InitializeComboBox()
        {
            try
            {
                string oldIp = GetCurrentIpAddresses();
                IpSecList.Add(oldIp);
                IpAddress = oldIp;
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("InitConfigReadFailed") + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }

            GetIpAddresses();
        }

        // 从配置文件中获取当前连接字符串中的 IP 地址
        public string GetCurrentIpAddresses()
        {
            try
            {
                string currentConnStr = ConfigHelper.GetConnectionString("BaseDb");
                if (!string.IsNullOrEmpty(currentConnStr))
                {
                    string ipPattern = @"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b";
                    Match ipMatch = Regex.Match(currentConnStr, ipPattern);
                    if (ipMatch.Success)
                    {
                        return ipMatch.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("ReloadConfigFailed") + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return null;
        }

        //从配置文件获取用户登录的 IP 地址并添加到下拉列表
        private void GetIpAddresses()
        {
            try
            {
                string ips = ConfigHelper.GetConnectionString("HistoricalIP");

                if (string.IsNullOrEmpty(ips)) return;

                var newIpList = ips.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                                   .Select(p => p.Trim())
                                   .ToList();

                foreach (var ip in newIpList)
                {
                    if (!IpSecList.Contains(ip))
                    {
                        IpSecList.Add(ip);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"{(string)Application.Current.FindResource("HistoryIpFailed")} {ex.Message}");
            }
        }

        //  UI 状态更新逻辑
        private void UpdateVisualState(string ip)
        {
            bool isValid = string.IsNullOrEmpty(ip) || ValidateIpAddress(ip);

            ValidIcon.Visibility = isValid && !string.IsNullOrEmpty(ip) ? Visibility.Visible : Visibility.Collapsed;
            InvalidIcon.Visibility = !isValid ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool ValidateIpAddress(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return false;
            string[] parts = ip.Split('.');
            if (parts.Length != 4) return false;

            foreach (string part in parts)
            {
                if (!int.TryParse(part, out int num) || num < 0 || num > 255)
                    return false;
            }
            return true;
        }

        // 按钮事件
        private void GetCurrentValue_Click(object sender, RoutedEventArgs e)
        {
            if (IpComboBox.Text.IsNullOrEmpty())
            {
                MessageBox.Show((string)Application.Current.FindResource("IpRequired"));
                return;
            }

            //  创建临时文件目录
            var path = AppDomain.CurrentDomain.RelativeSearchPath ?? AppDomain.CurrentDomain.BaseDirectory;
            // 定义文件路径
            string encryptedFilePath = Path.Combine(path, "config.data");
            // 检查原文件是否存在
            if (!File.Exists(encryptedFilePath))
            {
                MessageBox.Show($"{(string)Application.Current.FindResource("ConfigFileNotFound")}",
                   $"{(string)Application.Current.FindResource("Error")}", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                // 读取并解密文件
                byte[] encryptedBytes = File.ReadAllBytes(encryptedFilePath);
                byte[] plainBytes = SlmProcess.Decrypt_data_AES(encryptedBytes);
                string jsonStr = Encoding.UTF8.GetString(plainBytes);

                // 清理尾部多余字符
                jsonStr = ConfigHelper.TrimJsonTail(jsonStr);

                // 解析 JSON 字符串
                var jObject = JObject.Parse(jsonStr);

                // 获取当前连接字符串
                string currentIp = jObject["ConnectionStrings"]?["BaseDb"]?.ToString();

                if (!string.IsNullOrEmpty(currentIp))
                {
                    string ipPattern = @"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b";
                    Match ipMatch = Regex.Match(currentIp, ipPattern);

                    if (ipMatch.Success)
                    {
                        string oldIp = ipMatch.Value;
                        string newIp = IpComboBox.Text; 

                        // 替换连接字符串中的 IP
                        string newConnStr = currentIp.Replace(oldIp, newIp);

                        // 将修改后的连接字符串写回 JSON 对象中
                        jObject["ConnectionStrings"]["BaseDb"] = newConnStr;

                        // 获取修改后的完整 JSON 字符串
                        string modifiedJsonStr = jObject.ToString(Formatting.Indented); 

                        byte[] modifiedBytes = Encoding.UTF8.GetBytes(modifiedJsonStr);
                        byte[] newEncryptedBytes = SlmProcess.Encrypt_data_AES(modifiedBytes);
                        File.WriteAllBytes(encryptedFilePath, newEncryptedBytes);

                        MessageBox.Show((string)Application.Current.FindResource("SaveSuccess"));
                        this.Close();
                    }
                    else
                        MessageBox.Show((string)Application.Current.FindResource("IpParseFailed"),
                            (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                }
                else
                    MessageBox.Show((string)Application.Current.FindResource("ConnStringNotFound"),
                        (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("ConfigFailed") + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }

            try
            {
                ConfigHelper.EnsureInitialized();
                //IsUpdate = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("ReloadConfigFailed") + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        /// <summary>
        /// 将字节数组写入文件
        /// </summary>
        /// <param name="filePath">文件路径</param>
        /// <param name="data">要写入的数据</param>
        public static void WriteAllBytes(string filePath, byte[] data)
        {
            // 确保目录存在
            string directory = Path.GetDirectoryName(filePath);
            if (!Directory.Exists(directory) && !string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(filePath, data);
        }

        /// <summary>
        /// 读取文件的所有字节
        /// </summary>
        public static byte[] ReadAllBytes(string filePath)
        {
            return File.ReadAllBytes(filePath);
        }

        /// <summary>
        /// 写入加密文件
        /// </summary>
        public static void WriteEncryptedFile(string filePath, byte[] encryptedData)
        {
            // 保留目录创建逻辑
            string directory = Path.GetDirectoryName(filePath);
            if (!Directory.Exists(directory) && !string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // 直接写入密文
            File.WriteAllBytes(filePath, encryptedData);
        }

        /// <summary>
        /// 读取加密文件
        /// </summary>
        /// <param name="filePath">文件路径</param>
        /// <returns>纯密文字节数组</returns>
        public static byte[] ReadEncryptedFile(string filePath)
        {
            return File.ReadAllBytes(filePath);
        }

        /// <summary>
        /// 初始化数据库
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void BtnInitDb_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                //刷新数据与数据表
                ProgramInitHelper.CreatDb();
                ProgramInitHelper.CreatTable();

                //查询是否有数据
                var hasAdmin = _db.Queryable<User>().Any(u => u.UserPermissions == "管理员");
                if (!hasAdmin)
                {
                    User newUser = new User
                    {
                        UserName = "admin",
                        LoginName = "Admin",
                        WorkNumber = "admin",
                        Password = "�=�[�������Ʒ.�\u0019",   // Admin@8899
                        UserPermissions = "管理员",
                        IsLocked = 0
                    };
                    newUser.InitEntityWithId();
                    _db.Insertable(newUser).ExecuteCommand();
                }
                var superUser = _db.Queryable<User>().Any(u => u.UserPermissions == "超级管理员");
                if (!superUser)
                {
                    User newUser = new User
                    {
                        UserName = "initDB",
                        LoginName = "SuperAdmin",
                        WorkNumber = "administrator",
                        Password = "�f`��\u0018D\u0004\b����Q�",  	// SpAdmin@zk8899
                        UserPermissions = "超级管理员",
                        IsLocked = 0
                    };
                    newUser.InitEntityWithId();
                    _db.Insertable(newUser).ExecuteCommand();
                }
                MessageBox.Show((string)Application.Current.FindResource("InitSuccess"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("DbInitFailed") + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    /// <summary>
    /// 带验证结果的IP验证规则
    /// </summary>
    public class DetailedIpValidationRule : ValidationRule
    {
        public override ValidationResult Validate(object value, CultureInfo cultureInfo)
        {
            string input = value?.ToString()?.Trim() ?? string.Empty;

            // 1. 如果允许空值或初始加载时为空，直接返回有效
            if (string.IsNullOrEmpty(input))
            {
                return new ValidationResult(true, null);
            }

            // 检查基本格式
            string[] parts = input.Split('.');
            if (parts.Length != 4)
            {
                return new ValidationResult(false, $"IP地址必须有4个部分，当前有{parts.Length}个");
            }

            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], out int num))
                {
                    return new ValidationResult(false, $"第{i + 1}部分'{parts[i]}'不是有效数字");
                }

                if (num < 0 || num > 255)
                {
                    return new ValidationResult(false, $"第{i + 1}部分'{num}'超出范围(0-255)");
                }
            }

            return new ValidationResult(true, null);
        }
    }
}
