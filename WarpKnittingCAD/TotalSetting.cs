using System;
using System.Globalization;
using System.Threading;
using System.Windows;

namespace WarpKnittingCAD
{
    class TotalSetting
    {
        static ResourceDictionary chinese = new ResourceDictionary { Source = new Uri($"/language/Chinese.xaml", UriKind.Relative) };
        static ResourceDictionary english = new ResourceDictionary { Source = new Uri($"/language/English.xaml", UriKind.Relative) };

        /// <summary>出厂语言，也是 App.xaml 里默认合并的字典所对应的文化。</summary>
        public const string DefaultCulture = "zh-CN";

        public static event EventHandler LanguageChanged;

        public static void SwitchLanguage(string culture)
        {
            var dic = Application.Current.Resources.MergedDictionaries;

            // 先移除所有已合并的语言字典：App.xaml 初始合并的 Chinese.xaml 实例与下面的
            // chinese 静态实例并非同一对象，dic.Contains(chinese) 永远为 false，会导致旧字典残留、
            // 两种语言字典共存，FindResource/DynamicResource 命中哪个取决于字典顺序，状态不确定。
            for (int i = dic.Count - 1; i >= 0; i--)
            {
                string src = dic[i].Source?.OriginalString ?? string.Empty;
                if (src.IndexOf("Chinese.xaml", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    src.IndexOf("English.xaml", StringComparison.OrdinalIgnoreCase) >= 0)
                    dic.RemoveAt(i);
            }

            // 只保留目标语言字典，确保资源命中唯一且确定
            dic.Add(culture == "en-US" ? english : chinese);
            Thread.CurrentThread.CurrentUICulture = new CultureInfo(culture);

            // 落盘语言偏好：原实现只换运行期字典，重启后 App.xaml 又硬合并 Chinese.xaml，
            // 切过的语言从不被记住。存盘失败不影响本次运行，故只降级不抛。
            TryPersistCulture(culture);

            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        private static void TryPersistCulture(string culture)
        {
            try
            {
                var pref = WarpKnittingCAD.Util.UiPreferenceStore.Load();
                if (!string.Equals(pref.LanguageCulture, culture, StringComparison.OrdinalIgnoreCase))
                {
                    pref.LanguageCulture = culture;
                    WarpKnittingCAD.Util.UiPreferenceStore.Save(pref);
                }
            }
            catch
            {
                // 保存失败静默：宁可下次回到默认语言，也不让切换动作本身失败
            }
        }
    }
}
