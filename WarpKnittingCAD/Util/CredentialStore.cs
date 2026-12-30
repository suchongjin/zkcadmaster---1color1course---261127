using System;
using System.Security.Cryptography;
using System.Text;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD
{
    /// <summary>
    /// 登录凭据存储包装层。把"记住我"保存的账号/密码落进固定路径偏好文件
    /// (%AppData%\WarpKnittingCAD\UiPreference.json，见 UiPreferenceStore)，
    /// 密码在写入前用 DPAPI(当前用户作用域)加密、读取时解密，落盘绝不出现明文。
    /// LoginAccount 保持明文(非机密，且切号比较逻辑依赖其明文值)。
    /// 为何不再用 ConfigData 的 User scope 设置：其 user.config 目录名内含 AssemblyVersion，
    /// 而版本号为 "1.2.*" 每次编译自增，等于每次重新编译就丢掉记住的凭据。
    /// 注意：setter 即刻持久化(内部自调 Save)，调用方不必再显式 Save()。
    /// </summary>
    internal static class CredentialStore
    {
        // 密文标识前缀：用于区分"已加密"与"历史明文"，实现向后兼容
        private const string Mark = "dpapi:";
        // 附加熵：为解密集增加一道绑定，防止同机其它以同一用户运行的程序直接调用 Protect/Unprotect 互解
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ZKCAD.Credential.v1");

        /// <summary>记住的登录账号（明文，切号比较依赖）。赋值即持久化；传 null 归一为空串。</summary>
        public static string Account
        {
            get { return UiPreferenceStore.Load().LoginAccount; }
            set
            {
                var pref = UiPreferenceStore.Load();
                pref.LoginAccount = value ?? string.Empty;
                UiPreferenceStore.Save(pref);
            }
        }

        /// <summary>记住的登录密码(对外表现为明文)。getter 解密读出，setter 加密写入并持久化。</summary>
        public static string Password
        {
            get { return Unprotect(UiPreferenceStore.Load().PasswordCipher); }
            set
            {
                var pref = UiPreferenceStore.Load();
                pref.PasswordCipher = Protect(value) ?? string.Empty;
                UiPreferenceStore.Save(pref);
            }
        }

        /// <summary>是否记住过凭据：账号与密码密文任一非空。供启动时决定是否需要弹登录框。</summary>
        public static bool HasRememberedCredentials
        {
            get
            {
                var pref = UiPreferenceStore.Load();
                return !string.IsNullOrEmpty(pref.LoginAccount) || !string.IsNullOrEmpty(pref.PasswordCipher);
            }
        }

        /// <summary>加密：空/null 原样返回，以保持上层"是否为空即是否记住凭据"的判空语义。</summary>
        private static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain))
                return plain;
            try
            {
                byte[] enc = ProtectedData.Protect(
                    Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
                return Mark + Convert.ToBase64String(enc);
            }
            catch (CryptographicException)
            {
                // 极端环境(不可用 DPAPI)下退回明文，绝不因加密失败而阻断登录流程
                return plain;
            }
        }

        /// <summary>解密：无前缀视为历史明文原样返回；解密失败(换机/用户SID变化/数据损坏)返回空，由上层回退到弹登录框。</summary>
        private static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored))
                return stored;
            if (!stored.StartsWith(Mark))
                return stored;                                  // 旧版明文：下次保存时会自动转成密文
            try
            {
                byte[] raw = Convert.FromBase64String(stored.Substring(Mark.Length));
                byte[] dec = ProtectedData.Unprotect(raw, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(dec);
            }
            catch (Exception)
            {
                return string.Empty;                            // 凭据失效：当作未记住，触发正常登录
            }
        }
    }
}
