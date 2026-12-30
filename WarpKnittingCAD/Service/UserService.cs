using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SqlSugar;
using System;
using System.IO;
using System.Linq;
using System.Text;
using WarpKnittingCAD.Model.Common;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;
using WarpKnittingCAD.windows;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;

namespace WarpKnittingCAD.Service
{
    public class UserService
    {
        private ISqlSugarClient _db { get => DbHelper.Instance.Db; }
        ConfigDataBaseWindow windowInstance = new ConfigDataBaseWindow();
        public UserService()
        {
            //_db = DbHelper.Instance.Db;
        }

        public ReturnData But_UserLoginAsync(SendData<User> sd)
        {
            ReturnData rd = sd?.ToReturnData() ?? new ReturnData { Code = 500, Msg = "请求参数错误" };

            if (sd == null || sd.Data == null)
            {
                rd.Code = 201;
                rd.Msg = "请求参数错误";
                return rd;
            }

            var sdUser = sd.Data;
            string loginName = sdUser.LoginName?.Trim();
            string pwdName = sdUser.Password?.Trim();

            if (string.IsNullOrWhiteSpace(loginName))
            {
                rd.Code = 201;
                rd.Msg = "请输入用户名或工号";
                return rd;
            }

            if (string.IsNullOrWhiteSpace(pwdName))
            {
                rd.Code = 201;
                rd.Msg = "密码不能为空";
                return rd;
            }

            try
            {
                var user = _db.Queryable<User>()
                                    .First(u => u.LoginName == loginName || u.WorkNumber == loginName);

                bool passwordOk = false;

                if (user == null)
                {
                    rd.Code = 202;
                    rd.Msg = "账号或密码错误，请联系管理员";
                    return rd;
                }

                try
                {
                    //var encInput = SecurityEncDecryptExtensions.EncryptDES(pwdName.Trim());
                    byte[] curPassword = FileRWProcess.StringToBytes(pwdName.Trim());
                    byte[] encrypt_password = SlmProcess.Encrypt_data_AES(curPassword);
                    string encInput = FileRWProcess.ByteArrayToString_UTF8(encrypt_password);

                    if (FixedTimeEquals(encInput, user.Password))
                    {
                        passwordOk = true;
                    }
                }
                catch (Exception)
                {
                    passwordOk = false;
                }

                if (user == null || user.Id <= 0 || string.IsNullOrEmpty(user.Password) || !passwordOk)
                {
                    rd.Code = 202;
                    rd.Msg = "账号或密码错误，请联系管理员";
                    return rd;
                }

                if (user.IsLocked == 1)
                {
                    rd.Code = 204;
                    rd.Msg = "用户被锁定，无法登录！请联系管理员";
                    return rd;
                }

                string currentIp = windowInstance.GetCurrentIpAddresses();

                if (!string.IsNullOrEmpty(currentIp))
                {
                    try
                    {
                        string encryptedFilePath = "config.data";

                        if (File.Exists(encryptedFilePath))
                        {
                            byte[] encryptedBytes = File.ReadAllBytes(encryptedFilePath);
                            byte[] plainBytes = SlmProcess.Decrypt_data_AES(encryptedBytes);
                            string jsonStr = Encoding.UTF8.GetString(plainBytes);

                            jsonStr = ConfigHelper.TrimJsonTail(jsonStr);

                            var jObject = JObject.Parse(jsonStr);

                            string historicalIPs = jObject["ConnectionStrings"]?["HistoricalIP"]?.ToString();

                            bool ipExists = false;
                            if (!string.IsNullOrEmpty(historicalIPs))
                            {
                                var ipArray = historicalIPs.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                                                           .Select(p => p.Trim());
                                ipExists = ipArray.Contains(currentIp);
                            }

                            if (!ipExists)
                            {
                                string newIpConfig;
                                if (string.IsNullOrEmpty(historicalIPs))
                                {
                                    newIpConfig = currentIp;
                                }
                                else
                                {
                                    newIpConfig = historicalIPs.TrimEnd(';') + ";" + currentIp;
                                }

                                if (jObject["ConnectionStrings"] == null)
                                {
                                    jObject["ConnectionStrings"] = new JObject();
                                }
                                jObject["ConnectionStrings"]["HistoricalIP"] = newIpConfig;

                                string modifiedJsonStr = jObject.ToString(Formatting.Indented);
                                byte[] modifiedBytes = Encoding.UTF8.GetBytes(modifiedJsonStr);
                                byte[] newEncryptedBytes = SlmProcess.Encrypt_data_AES(modifiedBytes);

                                File.WriteAllBytes(encryptedFilePath, newEncryptedBytes);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"记录IP配置失败: {ex.Message}");
                    }
                }

                rd.Data = user;
                rd.Code = 200;
                rd.Msg = "登录成功";
                return rd;
            }
            catch (Exception)
            {
                // 建议将异常输出到日志系统
                rd.Code = 500;
                rd.Msg = "系统错误，请检查IP地址是否正确！";
                return rd;
            }
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            var xa = Encoding.UTF8.GetBytes(a);
            var xb = Encoding.UTF8.GetBytes(b);
            if (xa.Length != xb.Length)
            {
                int dummy = 0;
                int min = Math.Min(xa.Length, xb.Length);
                for (int i = 0; i < min; i++) dummy |= xa[i] ^ xb[i];
                return false;
            }
            int result = 0;
            for (int i = 0; i < xa.Length; i++) result |= xa[i] ^ xb[i];
            return result == 0;
        }
    }
}

