using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.TextFormatting;
using System.Windows.Shapes;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// InputMessage.xaml 的交互逻辑
    /// </summary>
    public partial class InputMessage : Window
    {
        public InputMessage()
        {
            InitializeComponent();
        }

        private string _promptText;
        /// <summary>可选：覆盖左侧提示标签文本（不设则沿用资源键 SchemeName）。向后兼容，既有调用方不受影响。</summary>
        public string PromptText
        {
            get => _promptText;
            set { _promptText = value; if (labelPrompt != null) labelPrompt.Content = value; }
        }
        /// <summary>输入框内容：用于外部预填初始名称(如回填选中色的组织名)与读取。set 于构造后(InitializeComponent 已完成)安全。</summary>
        public string InputText
        {
            get => textBox?.Text ?? string.Empty;
            set { if (textBox != null) textBox.Text = value ?? string.Empty; }
        }

        private string _messageText;
        /// <summary>可选：在输入框上方显示一段说明正文（不设则为空、不占位）。向后兼容，既有调用方不受影响。</summary>
        public string MessageText
        {
            get => _messageText;
            set
            {
                _messageText = value;
                if (textMessage != null)
                {
                    textMessage.Text = value;
                    textMessage.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
                }
            }
        }

        private void buttonCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void buttonOk_Click(object sender, RoutedEventArgs e)
        {
            this.Tag= textBox.Text.Trim();
            this.DialogResult= true;
            this.Close();
        }
    }
}
