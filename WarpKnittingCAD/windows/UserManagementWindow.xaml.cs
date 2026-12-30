//using Lx.Util.Helper;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;
using WarpKnittingCAD.Util.Helper;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// UserManagementWindow.xaml 的交互逻辑
    /// </summary>
    public partial class UserManagementWindow : Window
    {

        public ISqlSugarClient _db { get => DbHelper.Instance.Db; }
        private ObservableCollection<User> UserInfo = new ObservableCollection<User>();
        private System.Text.RegularExpressions.Regex _dangerSqlRegex =  new System.Text.RegularExpressions.Regex(
        @"[';""\-{}|&]|(/\*|\*/|--)|exec|insert|delete|update|drop|truncate|create",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // 正在编辑的用户
        private User editingUser;
        // 当前是否为新增
        private bool isAddingNew = false;
        MainWindow mainWindow;

        public UserManagementWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            this.mainWindow = mainWindow;
            this.Owner = mainWindow;
            LoadUserData();
            UserData.ItemsSource = UserInfo;
            DataObject.AddPastingHandler(LoginNameTextBox, LoginNameTextBox_Pasting);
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
        /// 查找所有用户
        /// </summary>
        public void LoadUserData()
        {
            // 如果是字符串精确或模糊匹配
            var UserList = _db.Queryable<User>()
                              .Where(u => !u.UserPermissions.Contains("超级管理员"))
                              .ToList();
            UserInfo = new ObservableCollection<User>(UserList);

            if (mainWindow.LoggingUser.UserPermissions == "超级管理员")
            {
                UpdateDataBtn.Visibility = Visibility.Visible;
                refreshDataBtn.Visibility = Visibility.Visible;
                CloseDbBtn.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateDataBtn.Visibility = Visibility.Collapsed;
                refreshDataBtn.Visibility = Visibility.Collapsed;
                CloseDbBtn.Visibility = Visibility.Collapsed;
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {

        }

        /// <summary>
        /// “添加用户”按钮(显示右侧编辑面板)
        /// </summary>
        private void AddUser_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 新建用户并初始化 Id
                editingUser = new User();
                editingUser.InitEntityWithId();

                // 设定默认值
                editingUser.WorkNumber = string.Empty;
                editingUser.LoginName = string.Empty;
                editingUser.UserName = string.Empty;
                editingUser.Mobile = string.Empty;
                editingUser.DeptId = string.Empty;
                editingUser.UserPermissions = string.Empty;
                editingUser.WorkLocation = string.Empty;
                editingUser.IsLocked = 0;

                isAddingNew = true;

                // 设置编辑面板标题
                EditPanelTitleText.Text = (string)Application.Current.FindResource("AddUser");

                // 填充/清空面板控件
                LoginNameTextBox.Text = editingUser.LoginName;
                LoginNameTextBox.Focus();
                LoginNameTextBox.CaretIndex = LoginNameTextBox.Text.Length;
                UserPermissionsComboBox.Text = editingUser.UserPermissions;
                SexComboBox.SelectedIndex = 0;
                WorkLocationTextBox.Text = editingUser.WorkLocation;
                JobNumberTextBox.Text = editingUser.WorkNumber;
                RealNameTextBox.Text = editingUser.UserName;
                PhoneNumberTextBox.Text = editingUser.Mobile;
                DepartmentTextBox.Text = editingUser.DeptId;
                IsLockedComboBox.SelectedIndex = editingUser.IsLocked == 1 ? 1 : 0;
                EditPanel.Visibility = Visibility.Visible;

            }
            catch (Exception ex)
            {
                MessageBox.Show("无法进入添加用户界面：" + ex.Message, 
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 修改按钮
        /// </summary>
        private void EditRow_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!(sender is Button btn)) return;

                var rowUser = btn.Tag as User ?? btn.DataContext as User;
                if (rowUser == null) return;

                // 创建编辑对象
                editingUser = new User
                {
                    Id = rowUser.Id,
                    WorkNumber = rowUser.WorkNumber,
                    LoginName = rowUser.LoginName,
                    UserName = rowUser.UserName,
                    Mobile = rowUser.Mobile,
                    DeptId = rowUser.DeptId,
                    UserPermissions = rowUser.UserPermissions,
                    WorkLocation = rowUser.WorkLocation,
                    IsLocked = rowUser.IsLocked,
                    Sex = rowUser.Sex
                };

                isAddingNew = false;

                UserData.SelectedItem = rowUser;
                UserData.ScrollIntoView(rowUser);

                // 标题
                EditPanelTitleText.Text = (string)Application.Current.FindResource("ModifyUser");
                // 填充编辑面板控件
                WorkLocationTextBox.Text = editingUser.WorkLocation ?? string.Empty;
                JobNumberTextBox.Text = editingUser.WorkNumber ?? string.Empty;
                RealNameTextBox.Text = editingUser.UserName ?? string.Empty;
                PhoneNumberTextBox.Text = editingUser.Mobile ?? string.Empty;
                DepartmentTextBox.Text = editingUser.DeptId?.ToString() ?? string.Empty;
                LoginNameTextBox.Text = editingUser.LoginName ?? string.Empty;
                IsLockedComboBox.SelectedIndex = editingUser.IsLocked == 1 ? 1 : 0;
                SexComboBox.SelectedIndex = editingUser.Sex == "女" ? 1 : 2;
                UserPermissionsComboBox.SelectedIndex = editingUser.UserPermissions switch
                {
                    "管理员" => 2,
                    "操作者" => 1,
                    _ => 0
                };

                // 显示编辑面板
                EditPanel.Visibility = Visibility.Visible;

            }
            catch (Exception ex)
            {
                MessageBox.Show("无法进入编辑状态：" + ex.Message, 
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!(sender is Button btn)) return;

                var rowUser = btn.Tag as User ?? btn.DataContext as User;
                if (rowUser == null)
                {
                    MessageBox.Show((string)Application.Current.FindResource("DeletedUserPrompt1"));
                    return;
                }

                var confirm = MessageBox.Show($"{(string)Application.Current.FindResource("DeletedUserPrompt1")} “{rowUser.UserName ?? rowUser.LoginName}”？",
                    (string)Application.Current.FindResource("DeleteConfirmation"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;

                // 从数据库删除
                try
                {
                    int affected = _db.Deleteable<User>().In(rowUser.Id).ExecuteCommand();
                    if (affected <= 0)
                    {
                        MessageBox.Show($"{(string)Application.Current.FindResource("DeletedUserPrompt2")}",
                            (string)Application.Current.FindResource("DeletionFailed"), MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
                catch (Exception dbEx)
                {
                    MessageBox.Show($"{(string)Application.Current.FindResource("DeletionUserPrompt3")}" + dbEx.Message,
                        (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // 从集合中移除并刷新视图
                if (UserInfo.Contains(rowUser))
                {
                    UserInfo.Remove(rowUser);
                }
                else
                {
                    var item = UserInfo.FirstOrDefault(u => u.Id == rowUser.Id);
                    if (item != null) UserInfo.Remove(item);
                }

                // 如果当前正在编辑的对象是被删除的，关闭编辑面板并清理状态
                if (editingUser != null && editingUser.Id == rowUser.Id)
                {
                    editingUser = null;
                    isAddingNew = false;
                    if (this.FindName("EditPanel") is FrameworkElement panel)
                        panel.Visibility = Visibility.Collapsed;
                }

                MessageBox.Show((string)Application.Current.FindResource("DeletedSuccessfully"),
                    (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{(string)Application.Current.FindResource("DeletionFailed")}: " + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 取消编辑
        /// </summary>
        private void CancelEdit_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 放弃当前编辑对象
                editingUser = null;
                isAddingNew = false;

                // 清空编辑面板控件（避免残留）
                LoginNameTextBox.Text = string.Empty;
                UserPermissionsComboBox.SelectedIndex = -1;
                SexComboBox.SelectedIndex = -1;
                WorkLocationTextBox.Text = string.Empty;
                JobNumberTextBox.Text = string.Empty;
                RealNameTextBox.Text = string.Empty;
                PhoneNumberTextBox.Text = string.Empty;
                DepartmentTextBox.Text = string.Empty;
                IsLockedComboBox.SelectedIndex = -1;

                EditPanel.Visibility = Visibility.Collapsed;

                UserData.Focus();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{(string)Application.Current.FindResource("CancelEditFailed")}: " + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 保存编辑或新增
        /// </summary>
        private void SaveEdit_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (editingUser == null)
                {
                    MessageBox.Show((string)Application.Current.FindResource("NoUserToSave"),
                        (string)Application.Current.FindResource("Prompt"), MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // 读取面板字段
                string loginName = LoginNameTextBox.Text;
                string userPerm = UserPermissionsComboBox.Text;
                string sex = SexComboBox.Text;
                string workLocation = WorkLocationTextBox.Text;
                string workNumber = JobNumberTextBox.Text.Trim() ?? string.Empty;
                string realName = RealNameTextBox.Text.Trim() ?? string.Empty;
                string phone = PhoneNumberTextBox.Text.Trim() ?? string.Empty;
                string deptId = DepartmentTextBox.Text.Trim() ?? string.Empty;
                int isLocked = 0;
                var lockCbSave = this.FindName("IsLockedComboBox") as ComboBox;
                if (lockCbSave != null)
                {
                    if (lockCbSave.SelectedValue != null) int.TryParse(lockCbSave.SelectedValue.ToString(), out isLocked);
                    else isLocked = lockCbSave.SelectedIndex >= 0 ? lockCbSave.SelectedIndex : 0;
                }

                // 基本校验
                if (string.IsNullOrWhiteSpace(loginName))
                {
                    MessageBox.Show((string)Application.Current.FindResource("LoginNameRequired"),
                        (string)Application.Current.FindResource("ValidationFailed"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 唯一性校验略（与之前一致）
                if (isAddingNew)
                {
                    var exists = _db.Queryable<User>().Where(u => u.LoginName == loginName || u.WorkNumber == workNumber).First();
                    if (exists != null)
                    {
                        MessageBox.Show((string)Application.Current.FindResource("UserExists"),
                            (string)Application.Current.FindResource("ValidationFailed"), MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
                else
                {
                    var exists = _db.Queryable<User>().Where(u => (u.LoginName == loginName || u.WorkNumber == workNumber) && u.Id != editingUser.Id).First();
                    if (exists != null)
                    {
                        MessageBox.Show((string)Application.Current.FindResource("UserExists"),
                            (string)Application.Current.FindResource("ValidationFailed"), MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }

                // 将界面值写回编辑对象
                editingUser.LoginName = loginName;
                editingUser.UserPermissions = userPerm;
                editingUser.Sex = sex;
                editingUser.WorkLocation = workLocation;
                editingUser.WorkNumber = workNumber;
                editingUser.UserName = realName;
                editingUser.Mobile = phone;
                editingUser.DeptId = deptId;
                editingUser.IsLocked = isLocked;

                if (isAddingNew)
                {
                    try
                    {
                        _db.Insertable(editingUser).ExecuteCommand();
                        UserInfo.Add(editingUser);
                        MessageBox.Show((string)Application.Current.FindResource("UserAddedSuccessfully"),
                            (string)Application.Current.FindResource("SaveSuccess"), MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    catch (Exception dbEx)
                    {
                        MessageBox.Show((string)Application.Current.FindResource("UserAddFailed") + dbEx.Message,
                            (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }
                else
                {
                    try
                    {
                        _db.Updateable(editingUser).ExecuteCommand();
                        var orig = UserInfo.FirstOrDefault(u => u.Id == editingUser.Id);
                        if (orig.Id == mainWindow.LoggingUser.Id)
                        {
                            mainWindow.LoggingUser = editingUser;

                            mainWindow.LoadLoggingInfo();

                            if (CredentialStore.Account != mainWindow.LoggingUser.LoginName
                                    || CredentialStore.Account != mainWindow.LoggingUser.WorkNumber)
                            {
                                CredentialStore.Account = mainWindow.LoggingUser.LoginName;   //赋值即落盘，无需再 Save
                            }
                        }

                        orig.WorkNumber = editingUser.WorkNumber;
                        orig.LoginName = editingUser.LoginName;
                        orig.UserPermissions = editingUser.UserPermissions;
                        orig.UserName = editingUser.UserName;
                        orig.Mobile = editingUser.Mobile;
                        orig.DeptId = editingUser.DeptId;
                        orig.WorkLocation = editingUser.WorkLocation;
                        orig.Sex = editingUser.Sex;
                        orig.IsLocked = editingUser.IsLocked;

                        MessageBox.Show((string)Application.Current.FindResource("UserUpdatedSuccessfully"),
                            (string)Application.Current.FindResource("Success"), MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    catch (Exception dbEx)
                    {
                        MessageBox.Show((string)Application.Current.FindResource("UserUpdateFailed") + dbEx.Message,
                            (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }

                CollectionViewSource.GetDefaultView(UserInfo).Refresh();

                editingUser = null;
                isAddingNew = false;
                if (this.FindName("EditPanel") is FrameworkElement panel) panel.Visibility = Visibility.Collapsed;
                UserData.Focus();
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("UserSaveFailed") + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 重置密码
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ResetPassword_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!(sender is Button btn)) return;

                var rowUser = btn.Tag as User ?? btn.DataContext as User;
                if (rowUser == null)
                {
                    MessageBox.Show($"{(string)Application.Current.FindResource("UserNotFound")}",
                        $"{(string)Application.Current.FindResource("Error")}", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var result = MessageBox.Show($"确认将用户 “{rowUser.UserName ?? rowUser.LoginName}” 的密码重置为默认值？",
                    (string)Application.Current.FindResource("ResetPwd_Title"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes) return;

                // 默认密码
                const string defaultPlain = "123456";
                string encrypted;
                try
                {
                    //encrypted = SecurityEncDecryptExtensions.EncryptDES(defaultPlain);
                    byte[] curPassword = FileRWProcess.StringToBytes(defaultPlain);
                    byte[] encrypt_password = SlmProcess.Encrypt_data_AES(curPassword);
                    encrypted = FileRWProcess.ByteArrayToString_UTF8(encrypt_password);

                }
                catch (Exception encEx)
                {
                    MessageBox.Show((string)Application.Current.FindResource("EncryptPwd_Failed") + encEx.Message,
                        (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                try
                {
                    int affected = _db.Updateable<User>()
                                      .SetColumns(u => new User { Password = encrypted })
                                      .Where(u => u.Id == rowUser.Id)
                                      .ExecuteCommand();
                    if (affected <= 0)
                    {
                        MessageBox.Show((string)Application.Current.FindResource("ResetPwd_DbFailed"),
                            (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
                catch (Exception dbEx)
                {
                    MessageBox.Show((string)Application.Current.FindResource("ResetPwd_ErrorMsg") + dbEx.Message,
                        (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var item = UserInfo.FirstOrDefault(u => u.Id == rowUser.Id);
                if (item != null)
                {
                    item.Password = encrypted;
                    CollectionViewSource.GetDefaultView(UserInfo).Refresh();
                }

                MessageBox.Show($"{(string)Application.Current.FindResource("ResetPwd_SuccessPrefix")}{defaultPlain}" +
                    (string)Application.Current.FindResource("ResetPwd_ModifyReminder"),
                    (string)Application.Current.FindResource("Success"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show((string)Application.Current.FindResource("ResetPwd_FailSuffix") + ex.Message,
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void PhoneNumberTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            //const string allowedSpecialChars = "-() ";

            // 使用正则表达式匹配整个将要输入的文本
            string proposedText = ((TextBox)sender).Text.Remove(((TextBox)sender).SelectionStart, ((TextBox)sender).SelectionLength)
                                                       .Insert(((TextBox)sender).SelectionStart, e.Text);

            Regex regex = new Regex(@"^[0-9\-()\s]*$"); // 只允许数字、-、()和空格

            e.Handled = !regex.IsMatch(proposedText);
        }

        private void LoginNameTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            var textBox = sender as TextBox;

            // 模拟输入后的完整字符串：光标前文本 + 新输入字符 + 光标后文本
            string fullText = textBox.Text.Substring(0, textBox.SelectionStart) +
                              e.Text +
                              textBox.Text.Substring(textBox.SelectionStart + textBox.SelectionLength);

            if (_dangerSqlRegex.IsMatch(fullText))
            {
                e.Handled = true; // 阻止输入
                MessageBox.Show((string)Application.Current.FindResource("Input_SpecialCharsInvalid"),
                    (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoginNameTextBox_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(DataFormats.Text))
            {
                var pasteText = e.DataObject.GetData(DataFormats.Text) as string;
                var textBox = sender as TextBox;

                if (!string.IsNullOrEmpty(pasteText))
                {
                    string fullText = textBox.Text.Substring(0, textBox.SelectionStart) +
                                      pasteText +
                                      textBox.Text.Substring(textBox.SelectionStart + textBox.SelectionLength);

                    if (_dangerSqlRegex.IsMatch(fullText))
                        e.CancelCommand();
                }
            }
            else
                e.CancelCommand();
        }

        private void JobNumberTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            foreach (var charStr in e.Text)
            {
                // 如果不是字母也不是数字，则将 Handled 设为 true
                if (!char.IsLetterOrDigit(charStr))
                {
                    e.Handled = true;
                    MessageBox.Show((string)Application.Current.FindResource("Input_AlphaNumericOnly"),
                        (string)Application.Current.FindResource("Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }
        }

        /// <summary>
        /// 更新程序后，refresh数据库可解决问题
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void refreshDataBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var user = mainWindow.LoggingUser;
                if (user.UserPermissions != "超级管理员")
                {
                    MessageBox.Show((string)Application.Current.FindResource("NoPermission_Current"),
                        (string)Application.Current.FindResource("NoPermission"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                ProgramInitHelper.CreatDb();
                ProgramInitHelper.CreatTable();
                MessageBox.Show((string)Application.Current.FindResource("RefreshSuccess"));
            }
            catch (Exception ex) 
            {
                Log.Error((string)Application.Current.FindResource("RefreshFailed") + ex,
                    (String)Application.Current.FindResource("ExError"), MessageBoxButton.OK, MessageBoxImage.Error);
            }

        }

        /// <summary>
        /// 执行外部SQL语句，更新数据库（更新程序无法解决的数据库问题）
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void UpdateDataBtn_Click(object sender, RoutedEventArgs e)
        {
            var user = mainWindow.LoggingUser;
            if (user.UserPermissions != "超级管理员")
            {
                MessageBox.Show((string)Application.Current.FindResource("NoPermission_Current"),
                    (string)Application.Current.FindResource("NoPermission"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            string filePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "初始化数据.sql");

            if (!File.Exists(filePath))
            {
                MessageBox.Show((string)Application.Current.FindResource("SQLFileNotFound") + $"{filePath}",
                    (string)Application.Current.FindResource("ExError"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                string sqlContent = File.ReadAllText(filePath, Encoding.UTF8);

                // 删除 SQL 注释内容
                sqlContent = Regex.Replace(sqlContent, @"/\*!.*?\*/", "", RegexOptions.Singleline);
                sqlContent = Regex.Replace(sqlContent, @"--.*", "");

                string[] sqlLines = sqlContent.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

                var db = _db; 

                Dictionary<string, string> tableColumnsCache = new Dictionary<string, string>();

                Regex insertRegex = new Regex(@"^INSERT\s+INTO\s+`?(\w+)`?\s+VALUES\s*\((.*)\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

                int executedCount = 0;

                foreach (string line in sqlLines)
                {
                    string trimedLine = line.Trim();
                    if (string.IsNullOrEmpty(trimedLine)) continue;

                    // 跳过非数据操作语句
                    if (trimedLine.StartsWith("DROP", StringComparison.OrdinalIgnoreCase) ||
                        trimedLine.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) ||
                        trimedLine.StartsWith("LOCK", StringComparison.OrdinalIgnoreCase) ||
                        trimedLine.StartsWith("UNLOCK", StringComparison.OrdinalIgnoreCase) ||
                        trimedLine.StartsWith("SET ", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Match match = insertRegex.Match(trimedLine);
                    if (match.Success)
                    {
                        string tableName = match.Groups[1].Value;
                        string valuesPart = match.Groups[2].Value;

                        // 如果还没获取过这个表的列名，则通过 SqlSugar 获取并缓存
                        if (!tableColumnsCache.ContainsKey(tableName))
                        {
                            try
                            {
                                // 利用 SqlSugar 获取表结构信息
                                var columns = db.DbMaintenance.GetColumnInfosByTableName(tableName);
                                if (columns != null && columns.Count > 0)
                                {
                                    List<string> colNames = new List<string>();
                                    foreach (var col in columns)
                                    {
                                        colNames.Add($"`{col.DbColumnName}`");
                                    }
                                    tableColumnsCache[tableName] = string.Join(", ", colNames);
                                }
                                else
                                    tableColumnsCache[tableName] = "";
                            }
                            catch
                            {
                                tableColumnsCache[tableName] = "";
                            }
                        }

                        string columnsStr = tableColumnsCache[tableName];
                        string finalSql;

                        if (!string.IsNullOrEmpty(columnsStr))
                            finalSql = $"INSERT INTO `{tableName}` ({columnsStr}) VALUES ({valuesPart});";
                        else
                            finalSql = trimedLine;

                        db.Ado.ExecuteCommand(finalSql);
                        executedCount++;
                    }
                    else
                    {
                        db.Ado.ExecuteCommand(trimedLine);
                        executedCount++;
                    }
                }

                MessageBox.Show($"{(string)Application.Current.FindResource("BaseDataUpdateSuccess")}{executedCount}",
                    $"{(string)Application.Current.FindResource("Prompt")}", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{(string)Application.Current.FindResource("BaseDataUpdateFailed")}{ex.Message}",
                    $"{(string)Application.Current.FindResource("Error")}", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CloseDbBtn_Click(object sender, RoutedEventArgs e)
        {
            var user = mainWindow.LoggingUser;
            if (user.UserPermissions != "超级管理员")
            {
                MessageBox.Show($"{(string)Application.Current.FindResource("NoPermission_Current")}",
                   $"{(string)Application.Current.FindResource("NoPermission")}", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (GlobalData.OpDbModify)
            {
                try
                {
                    ModifyConfig("false");
                    MessageBox.Show($"{(string)Application.Current.FindResource("CloseSuccess")}",
                        $"{(string)Application.Current.FindResource("Prompt")}", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"{(string)Application.Current.FindResource("OperationFailed")}{ex.Message}",
                        $"{(string)Application.Current.FindResource("Error")}", MessageBoxButton.OK, MessageBoxImage.Error);
                }

            }
            else
            {
                try
                {
                    var result = MessageBox.Show($"{(string)Application.Current.FindResource("DevModeClosed")}",
                            (string)Application.Current.FindResource("Prompt"),
                           MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (result == MessageBoxResult.Yes)
                    {
                        ModifyConfig("true");
                        MessageBox.Show($"{(string)Application.Current.FindResource("OpenSuccess")}",
                            $"{(string)Application.Current.FindResource("Prompt")}", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"{(string)Application.Current.FindResource("OperationFailed")}{ex.Message}",
                        $"{(string)Application.Current.FindResource("Error")}", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ModifyConfig(string isOpen)
        {
            //  创建临时文件目录
            var path = AppDomain.CurrentDomain.RelativeSearchPath ?? AppDomain.CurrentDomain.BaseDirectory;

            // 定义文件路径
            string encryptedFilePath = System.IO.Path.Combine(path, "config.data");

            // 检查原文件是否存在
            if (!File.Exists(encryptedFilePath))
            {
                MessageBox.Show($"{(string)Application.Current.FindResource("ConfigFileNotFound")}",
                    $"{(string)Application.Current.FindResource("Error")}", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // 读取并解密文件
            byte[] encryptedBytes = File.ReadAllBytes(encryptedFilePath);
            byte[] plainBytes = SlmProcess.Decrypt_data_AES(encryptedBytes);
            string jsonStr = Encoding.UTF8.GetString(plainBytes);

            // 清理尾部多余字符
            jsonStr = ConfigHelper.TrimJsonTail(jsonStr);

            // 解析 JSON 字符串
            var jObject = JObject.Parse(jsonStr);

            // 获取当前值
            string currentValue = jObject["OpDbModify"]?.ToString();
            //修改
            string newConnStr = currentValue.Replace(currentValue, isOpen);
            jObject["OpDbModify"] = newConnStr;

            // 获取修改后的完整 JSON 字符串
            string modifiedJsonStr = jObject.ToString(Formatting.Indented);

            byte[] modifiedBytes = Encoding.UTF8.GetBytes(modifiedJsonStr);
            byte[] newEncryptedBytes = SlmProcess.Encrypt_data_AES(modifiedBytes);
            File.WriteAllBytes(encryptedFilePath, newEncryptedBytes);
        }
    }
}
