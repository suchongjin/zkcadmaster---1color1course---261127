using SqlSugar;
using System;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper; 

namespace WarpKnittingCAD.windows
{
    public partial class UserCenterWindow : Window
    {
        private readonly MainWindow mainWindow;
        private readonly UserCenterModel vm;
        private readonly ISqlSugarClient _db = DbHelper.Instance.Db;
        //private static readonly Regex OnlyAlphaNumericRegex = new Regex("^[a-zA-Z0-9]$");

        public UserCenterWindow(MainWindow mainWindow)
        {
            InitializeComponent();

            this.mainWindow = mainWindow;
            this.Owner = mainWindow;

            vm = new UserCenterModel
            {
                CurrentUser = mainWindow.LoggingUser
            };

            this.DataContext = vm;
            CreateCommand();
        }

        private void CreateCommand()
        {
            RoutedCommand winESC = new RoutedCommand();
            winESC.InputGestures.Add(new KeyGesture(Key.Escape));// 指定ESC键为触发键

            CommandBindings.Add(new CommandBinding(winESC, Window_Close));//绑定
        }

        private void Window_Close(object sender, ExecutedRoutedEventArgs e)
        {
            this.Close();
        }

        /// <summary>
        /// 切换显示密码编辑区
        /// </summary>
        private void ChangePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (PasswordEditPanel.Visibility == Visibility.Visible)
                {
                    // 已展开则折叠并清空
                    PasswordEditPanel.Visibility = Visibility.Collapsed;
                    ClearPasswordBoxes();
                }
                else
                {
                    PasswordEditPanel.Visibility = Visibility.Visible;
                    OldPasswordBox.Focus();
                }
            }
            catch (Exception ex)
            {
                ShowPrompt("PwdOpFailed", "Error", MessageBoxImage.Error, ex.Message);
            }
        }

        private void CancelPasswordButton_Click(object sender, RoutedEventArgs e)
        {
            PasswordEditPanel.Visibility = Visibility.Collapsed;
            ClearPasswordBoxes();
        }

        private void ClearPasswordBoxes()
        {
            OldPasswordBox.Password = string.Empty;
            NewPasswordBox.Password = string.Empty;
            ConfirmPasswordBox.Password = string.Empty;
        }

        /// <summary>
        /// 本窗口提示框的统一出口：走 MessageDialog 而非原生 MessageBox。
        /// 原生框在本机即使传 owner 仍按屏幕居中，且正文原先是硬编码中文字面量，英文界面下会整段中文；
        /// MessageDialog 按 Owner 居中，正文与标题均取语言字典键，中英文界面下整套一致。
        /// </summary>
        /// <param name="messageKey">正文语言键</param>
        /// <param name="titleKey">标题语言键（Error/ValidationFailed/Success 为既有键，VerifyFailed 本轮新增）</param>
        /// <param name="image">图标级别，逐处沿用调用点原先传给原生框的值，不借统一出口改观感</param>
        /// <param name="suffix">追加在正文后的动态内容（ex.Message 等），可省略；需拼接的前缀键已自带冒号与间隔</param>
        private void ShowPrompt(string messageKey, string titleKey, MessageBoxImage image, string suffix = null)
        {
            MessageDialog.Show(this,
                (string)Application.Current.FindResource(messageKey) + suffix,
                (string)Application.Current.FindResource(titleKey), MessageBoxButton.OK, image);
        }

        /// <summary>
        /// 保存新密码
        /// </summary>
        private void SavePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var user = vm.CurrentUser;
                if (user == null)
                {
                    ShowPrompt("PwdUserNotFound", "Error", MessageBoxImage.Warning);
                    return;
                }

                string cur = OldPasswordBox.Password ?? string.Empty;
                string npw = NewPasswordBox.Password ?? string.Empty;
                string conf = ConfirmPasswordBox.Password ?? string.Empty;

                if (string.IsNullOrWhiteSpace(cur))
                {
                    ShowPrompt("PwdInputCurrent", "ValidationFailed", MessageBoxImage.Warning);
                    OldPasswordBox.Focus();
                    return;
                }
                if (string.IsNullOrWhiteSpace(npw))
                {
                    ShowPrompt("PwdInputNew", "ValidationFailed", MessageBoxImage.Warning);
                    NewPasswordBox.Focus();
                    return;
                }
                if (npw != conf)
                {
                    ShowPrompt("PwdNotMatch", "ValidationFailed", MessageBoxImage.Warning);
                    ConfirmPasswordBox.Focus();
                    return;
                }
                bool ok = false;
                try
                {
                    //var enc = SecurityEncDecryptExtensions.EncryptDES(cur.Trim());
                    byte[] curPassword = FileRWProcess.StringToBytes(cur.Trim());
                    byte[] encrypt_password = SlmProcess.Encrypt_data_AES(curPassword);
                    string enc = FileRWProcess.ByteArrayToString_UTF8(encrypt_password);
                    ok = enc == user.Password;
                }
                catch (Exception exVerify)
                {
                    ShowPrompt("PwdVerifyFailed", "Error", MessageBoxImage.Error, exVerify.Message);
                    return;
                }

                if (!ok)
                {
                    ShowPrompt("PwdCurrentWrong", "VerifyFailed", MessageBoxImage.Warning);
                    return;
                }

                try
                {
                    //var encrypted = SecurityEncDecryptExtensions.EncryptDES(npw.Trim());
                    byte[] newPassword = FileRWProcess.StringToBytes(npw.Trim());
                    byte[] encrypt_password = SlmProcess.Encrypt_data_AES(newPassword);
                    string encrypted = FileRWProcess.ByteArrayToString_UTF8(encrypt_password);

                    int affected = _db.Updateable<User>().SetColumns(u => new User { Password = encrypted }).Where(u => u.Id == user.Id).ExecuteCommand();
                    if (affected <= 0)
                    {
                        ShowPrompt("PwdSaveDbFailed", "Error", MessageBoxImage.Error);
                        return;
                    }

                    // 同步内存对象
                    user.Password = encrypted;
                    // 若 mainWindow 维护 LoggingUser 引用则同步
                    if (mainWindow?.LoggingUser != null && mainWindow.LoggingUser.Id == user.Id)
                    {
                        mainWindow.LoggingUser.Password = encrypted;
                    }

                    ShowPrompt("PwdChanged", "Success", MessageBoxImage.Information);
                    PasswordEditPanel.Visibility = Visibility.Collapsed;
                    ClearPasswordBoxes();
                }
                catch (Exception exSave)
                {
                    ShowPrompt("PwdSaveError", "Error", MessageBoxImage.Error, exSave.Message);
                }
            }
            catch (Exception ex)
            {
                ShowPrompt("PwdChangeFailed", "Error", MessageBoxImage.Error, ex.Message);
            }
        }

        private void ConfirmPasswordBox_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
        {

        }

    }
}

namespace WarpKnittingCAD.windows
{
    public partial class UserCenterModel : INotifyPropertyChanged
    {
        private User _currentUser;
        public User CurrentUser
        {
            get => _currentUser;
            set
            {
                if (_currentUser != value)
                {
                    _currentUser = value;
                    OnPropertyChanged(nameof(CurrentUser));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
