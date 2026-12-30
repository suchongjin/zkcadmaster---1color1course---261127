using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WarpKnittingCAD.Components
{
    /// <summary>
    /// PasswordBoxWithEye.xaml 的交互逻辑
    /// </summary>
    public partial class PasswordBoxWithEye : UserControl
    {
        private bool _isPasswordVisible = false;
        private bool _isInternalUpdate = false; // 用于防止互相赋值导致的死循环

        public PasswordBoxWithEye()
        {
            InitializeComponent();
        }

        // 密码依赖属性（可选，方便绑定）
        public string Password
        {
            get { return (string)GetValue(PasswordProperty); }
            set { SetValue(PasswordProperty, value); }
        }

        public static readonly DependencyProperty PasswordProperty =
            DependencyProperty.Register("Password", typeof(string), typeof(PasswordBoxWithEye),
                new PropertyMetadata(string.Empty, OnPasswordPropertyChanged));

        private static void OnPasswordPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (PasswordBoxWithEye)d;
            // 只有当外部修改密码时才更新，避免输入时冲突
            if (control.PasswordBox.Password != e.NewValue?.ToString())
            {
                control.PasswordBox.Password = e.NewValue?.ToString();
            }
        }

        /// <summary>
        /// 只读开关：仅锁住输入，眼睛按钮仍可切换明文查看（供无修改权限者查看已存凭据）。
        /// </summary>
        public bool IsReadOnly
        {
            get { return (bool)GetValue(IsReadOnlyProperty); }
            set { SetValue(IsReadOnlyProperty, value); }
        }

        public static readonly DependencyProperty IsReadOnlyProperty =
            DependencyProperty.Register("IsReadOnly", typeof(bool), typeof(PasswordBoxWithEye),
                new PropertyMetadata(false, OnIsReadOnlyPropertyChanged));

        // 输入拦截是否已挂上，避免重复挂接同组事件
        private bool _inputBlockersAttached;

        private static void OnIsReadOnlyPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (PasswordBoxWithEye)d;
            bool readOnly = (bool)e.NewValue;

            // TextBox 侧有原生 IsReadOnly，直接设（它一并把退格/删除/剪切/粘贴都管住）
            control.VisiblePasswordTextBox.IsReadOnly = readOnly;

            // WPF 的 PasswordBox 没有 IsReadOnly 属性（那是 WinForms 的），只能自己拦输入。
            // 不用 Focusable=false 是因为那会连带取消选中与复制，用户连“看一眼自己拷走”都不行。
            if (readOnly)
                control.AttachInputBlockers();
            else
                control.DetachInputBlockers();
        }

        private void AttachInputBlockers()
        {
            if (_inputBlockersAttached) return;
            PasswordBox.PreviewTextInput += BlockInput_PreviewTextInput;
            PasswordBox.PreviewKeyDown += BlockInput_PreviewKeyDown;
            DataObject.AddPastingHandler(PasswordBox, BlockInput_Pasting);
            _inputBlockersAttached = true;
        }

        private void DetachInputBlockers()
        {
            if (!_inputBlockersAttached) return;
            PasswordBox.PreviewTextInput -= BlockInput_PreviewTextInput;
            PasswordBox.PreviewKeyDown -= BlockInput_PreviewKeyDown;
            DataObject.RemovePastingHandler(PasswordBox, BlockInput_Pasting);
            _inputBlockersAttached = false;
        }

        private void BlockInput_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // 字符输入（含中文输入法上屏）都走 TextInput，拦掉即无法插入
            e.Handled = true;
        }

        private void BlockInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // 退格/删除会直接改内容但不走 TextInput，需单独拦；Ctrl+X 剪切、Ctrl+V 粘贴同理，Ctrl+C 复制放行
            if (e.Key == Key.Back || e.Key == Key.Delete)
            {
                e.Handled = true;
                return;
            }
            if ((e.Key == Key.X || e.Key == Key.V)
                && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
            }
        }

        private void BlockInput_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            // 右键菜单与拖放粘贴不走 PreviewKeyDown，靠粘贴处理器一并压住
            e.CancelCommand();
        }

        private void EyeButton_Click(object sender, RoutedEventArgs e)
        {
            _isPasswordVisible = !_isPasswordVisible;

            if (_isPasswordVisible)
            {
                // --- 切换到显示密码模式 ---

                // 1. 获取当前光标位置
                int caretIndex = GetPasswordBoxCaretIndex();

                // 2. 切换可见性
                PasswordBox.Visibility = Visibility.Collapsed;
                VisiblePasswordTextBox.Visibility = Visibility.Visible;

                // 3. 同步文本
                VisiblePasswordTextBox.Text = PasswordBox.Password;

                // 4. 设置焦点和光标位置
                VisiblePasswordTextBox.Focus();
                if (caretIndex >= 0 && caretIndex <= VisiblePasswordTextBox.Text.Length)
                {
                    VisiblePasswordTextBox.CaretIndex = caretIndex;
                }
                else
                {
                    VisiblePasswordTextBox.CaretIndex = VisiblePasswordTextBox.Text.Length;
                }

                // 5. 切换图标
                EyeOpenIcon.Visibility = Visibility.Collapsed;
                EyeClosedIcon.Visibility = Visibility.Visible;
            }
            else
            {
                // --- 切换回隐藏密码模式 ---

                // 1. 获取当前文本框的光标位置
                int caretIndex = VisiblePasswordTextBox.CaretIndex;

                // 2. 切换可见性
                VisiblePasswordTextBox.Visibility = Visibility.Collapsed;
                PasswordBox.Visibility = Visibility.Visible;

                // 3. 同步密码
                PasswordBox.Password = VisiblePasswordTextBox.Text;

                // 4. 设置焦点和光标位置
                PasswordBox.Focus();

                // 安全地设置光标位置，不使用 Select 方法，直接操作 Selection
                SetPasswordBoxCaretIndex(caretIndex);

                // 5. 切换图标
                EyeOpenIcon.Visibility = Visibility.Visible;
                EyeClosedIcon.Visibility = Visibility.Collapsed;
            }
        }

        // 获取 PasswordBox 的光标位置
        private int GetPasswordBoxCaretIndex()
        {
            // 通过反射或缓存的方式获取光标位置（PasswordBox 没有 CaretIndex 属性）
            // 这里使用一个简化的方式，因为精确获取 PasswordBox 光标比较麻烦
            // 通常我们假设在切换时用户关注的是末尾或者当前位置

            // 如果需要精确获取，可以使用 Windows API (GetCaretPos) 或反射获取 selectionStart
            // 这里为了代码简洁，返回 -1 表示默认移动到末尾，或者在输入时保持状态
            // 如果您正在输入，TextBox 的 CaretIndex 是准确的；切回 PasswordBox 时尽量保持末尾即可
            return -1;
        }

        // 设置 PasswordBox 的光标位置
        private void SetPasswordBoxCaretIndex(int index)
        {
            // PasswordBox 没有 CaretIndex 属性，我们需要处理选择
            try
            {
                int length = PasswordBox.Password.Length;
                if (index < 0 || index > length) index = length;

                // 方法1：尝试使用 Select 方法 (标准 WPF 支持)
                // PasswordBox.Select(index, 0); 

                // 方法2：如果 Select 不存在或报错，可以使用 Selection 属性 (更通用)
                // PasswordBox 的 Selection 属性是 TextSelection 类型，有 Select 方法
                // 但通常 PasswordBox.Select 是可以直接用的。如果不放心，可以加判断：

                SetSelection(PasswordBox,index,0);
                //var selection = PasswordBox.Sele;
                //if (selection != null)
                //{
                //    selection.Select(index, 0);
                //}
            }
            catch
            {
                // 如果设置失败，默认不做处理，光标通常会在 0 位置
            }
        }

        private void SetSelection(PasswordBox passwordBox, int start, int length)
        {
            passwordBox.GetType()
            .GetMethod("Select", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.Invoke(passwordBox, new object[] { start, length });
        }

        private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (!_isInternalUpdate)
            {
                _isInternalUpdate = true;
                VisiblePasswordTextBox.Text = PasswordBox.Password;

                // 更新依赖属性，通知外部绑定
                Password = PasswordBox.Password;

                _isInternalUpdate = false;
            }
        }

        private void VisiblePasswordTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isInternalUpdate)
            {
                _isInternalUpdate = true;
                PasswordBox.Password = VisiblePasswordTextBox.Text;

                // 更新依赖属性
                Password = VisiblePasswordTextBox.Text;

                _isInternalUpdate = false;
            }
        }
    }
}
