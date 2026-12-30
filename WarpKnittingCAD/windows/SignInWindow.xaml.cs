using SqlSugar;
using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarpKnittingCAD.Model.Common;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Service;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;
using WarpKnittingCAD.windows;

namespace WarpKnittingCAD
{
    /// <summary>
    /// SignInWindow.xaml 的交互逻辑
    /// </summary>
    public partial class SignInWindow : Window
    {
        private MainWindow MainWindow;
        public ISqlSugarClient _db { get => DbHelper.Instance.Db; }  // 数据库操作对象 

        private string _currentCaptcha = string.Empty;
        private readonly Random _rand = new();

        public SignInWindow(MainWindow mainWindow)
        {
            MainWindow = mainWindow;
            InitializeComponent();
            // initialize captcha after component loaded
            GenerateCaptcha();
        }
        /// <summary>
        /// 登录（异步）
        /// </summary>
        private void SignInButton_Click(object sender, RoutedEventArgs e)
        {
#if false//DEBUG
            MainWindow.successSignFlag = true;
            this.Close();
            return;
#endif
            // 验证验证码
            var captchaInput = this.FindName("CaptchaInput") as System.Windows.Controls.TextBox;
            var captchaImage = this.FindName("CaptchaImage") as System.Windows.Controls.Image;

            var userInputCaptcha = captchaInput?.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(userInputCaptcha))
            {
                MessageBox.Show("请输入验证码");
                return;
            }

            if (!string.Equals(userInputCaptcha, _currentCaptcha, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("验证码不正确，请重试");
                GenerateCaptcha();
                if (captchaInput != null) captchaInput.Text = string.Empty;
                return;
            }

            GenerateCaptcha();

            #region 测试登录
            UserService userService = new UserService();
            var loginName = UserNameText.Text.Trim();
            var pwd = PasswordBoxWithEye.Password.Trim();

            var sendData = new SendData<User>
            {
                Data = new()
                {
                    LoginName = loginName,
                    Password = pwd,
                }
            };

            SignIn(userService, sendData, loginName);

            if (CustomLogin.IsChecked == true)
            {
                CredentialStore.Account = loginName;        //赋值即写入固定路径偏好层(不随编译版本目录漂移)
                CredentialStore.Password = pwd;             //经 DPAPI 加密后落盘，偏好文件内不出现明文
            }
            else
            {
                CredentialStore.Account = string.Empty;
                CredentialStore.Password = string.Empty;    //清空(空值原样存，保持判空语义)
            }
            #endregion
        }

        public void SignIn(UserService userService, SendData<User> sendData, string loginName)
        {
            try
            {
                ConfigDataBaseWindow configDataBase = new ConfigDataBaseWindow();

                ProgramInitHelper.Init();

                var res = userService.But_UserLoginAsync(sendData);

                if (res == null)
                {
                    MessageBox.Show("服务响应异常");
                    return;
                }

                if (res.Code != 200)
                {
                    MessageBox.Show(res.Msg);
                }
                else
                {
                    MainWindow.LoggingUser = _db.Queryable<User>().First(u => u.LoginName == loginName || u.WorkNumber == loginName);
                    MainWindow.successSignFlag = true;
                    MainWindow.LoadLoggingInfo();

                    // 记录登录日志
                    UserLoginLog userlog = new UserLoginLog()
                    {
                        UserId = MainWindow.LoggingUser.Id,
                        LoginName = MainWindow.LoggingUser.UserName,
                        WorkNumber = MainWindow.LoggingUser.WorkNumber,
                        LastLoginTime = DateTime.Now,
                        LoginChannel = 0
                    };
                    userlog.InitEntityWithId();
                    //必须同步执行，不能写成 ExecuteCommandAsync() 不 await：
                    //该异步 INSERT 与后续所有查询共用 DbHelper 那条连接（各窗体的 _db 是
                    //get => DbHelper.Instance.Db，同一时刻求值到同一 client），fire-and-forget 会让
                    //它的 DataReader 一直挂到 400ms 之后才释放；而调用方紧接着就回到
                    //RibbonWindow_Loaded 执行 LoadCoverButton 的查询，撞上即抛
                    //"There is already an open DataReader"，没撞上就正常——这正是"绑定组织有时候读不到"
                    //且非必现的根因（竞速，不取决于数据取决于时序）。
                    //登录日志本就一条 INSERT，同步等待的开销落在用户点下登录按钮之后，感知不到。
                    _db.Insertable(userlog).ExecuteCommand();

                    // 登录成功后补发遥测 login 事件：startup 事件在 App.OnStartup 发出时用户尚未登录
                    // （userId=0、loginName 空），此处 MainWindow.LoggingUser 已赋值，
                    // ReportEventAsync 内部自行 FindMainWindow() 取完整用户信息。
                    // fire-and-forget：失败只记 Serilog Warning，不弹框也不阻断登录流程。
                    CloudService.ReportLogin();

                    this.Close();
                }
            }
            catch (Exception ex)
            {
                // 建议记录异常到日志系统
                MessageBox.Show("登录时发生异常，请稍后重试：" + ex.Message);
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!MainWindow.successSignFlag)
                MainWindow.Close();
        }

        private void Window_Close(object sender, ExecutedRoutedEventArgs e)
        {
            //MainWindow.signInWindow = null;
            if (!MainWindow.successSignFlag)
                MainWindow.Close();
        }

        private void CaptchaImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            GenerateCaptcha();
        }

        private SolidColorBrush _TextBrush;
        // 字体大小常量
        private const double CaptchaFontSize = 16;

        private void GenerateCaptcha(int length = 4)
        {
            const string chars = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // omit confusing chars
            var sb = new StringBuilder();
            for (int i = 0; i < length; i++)
            {
                sb.Append(chars[_rand.Next(chars.Length)]);
            }
            _currentCaptcha = sb.ToString();

            int width = 100, height = 32;

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                // background
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));

                // noise lines
                for (int i = 0; i < 6; i++)
                {
                    var color = Color.FromArgb((byte)_rand.Next(100, 200), (byte)_rand.Next(0, 256), (byte)_rand.Next(0, 256), (byte)_rand.Next(0, 256));
                    var pen = new System.Windows.Media.Pen(new SolidColorBrush(color), 1);
                    pen.Freeze();
                    var x1 = _rand.Next(width);
                    var y1 = _rand.Next(height);
                    var x2 = _rand.Next(width);
                    var y2 = _rand.Next(height);
                    dc.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
                }

                // draw text
                var typeface = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                var textColor = Color.FromArgb((byte)_rand.Next(50, 180), (byte)_rand.Next(0, 256), (byte)_rand.Next(0, 256), (byte)_rand.Next(0, 256));
                _TextBrush = new SolidColorBrush(textColor);
                var formatted = new FormattedText(
                    _currentCaptcha ?? string.Empty, 
                    CultureInfo.InvariantCulture, 
                    FlowDirection.LeftToRight, 
                    typeface ?? new Typeface("Consolas"), 
                    CaptchaFontSize, 
                    _TextBrush,
                    1.0)
                {
                    TextAlignment = TextAlignment.Center
                };

                var textPoint = new Point((width - formatted.Width) / 2, (height - formatted.Height) / 2);
                dc.DrawText(formatted, textPoint);
            }

            var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();

            var captchaImage = this.FindName("CaptchaImage") as System.Windows.Controls.Image;
            if (captchaImage != null)
            {
                captchaImage.Dispatcher.Invoke(() => captchaImage.Source = rtb);
            }
        }

        private void Hyperlink_Click(object sender, RoutedEventArgs e)
        {
            ConfigDataBaseWindow configDataBaseWindow = new();
            configDataBaseWindow.ShowDialog();
        }
    }
}
