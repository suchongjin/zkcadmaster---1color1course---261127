using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace WarpKnittingCAD
{
    [TemplatePart(Name = "UpButtonElement", Type = typeof(RepeatButton))]
    [TemplatePart(Name = "DownButtonElement", Type = typeof(RepeatButton))]
    [TemplateVisualState(Name = "Positive", GroupName = "ValueStates")]
    [TemplateVisualState(Name = "Negative", GroupName = "ValueStates")]
    [TemplateVisualState(Name = "Focused", GroupName = "FocusedStates")]
    [TemplateVisualState(Name = "Unfocused", GroupName = "FocusedStates")]
    public class NumericUpDown : Control
    {
        public NumericUpDown()
        {
            DefaultStyleKey = typeof(NumericUpDown);
            this.IsTabStop = true;
        }

        public static readonly DependencyProperty ValueProperty =
            DependencyProperty.Register(
                "Value", typeof(int), typeof(NumericUpDown),
                new PropertyMetadata(
                    new PropertyChangedCallback(ValueChangedCallback)));

        public int Value
        {
            get
            {
                return (int)GetValue(ValueProperty);
            }

            set
            {
                SetValue(ValueProperty, value);
            }
        }

        private static void ValueChangedCallback(DependencyObject obj,
            DependencyPropertyChangedEventArgs args)
        {
            NumericUpDown ctl = (NumericUpDown)obj;
            int newValue = (int)args.NewValue;

            // Call UpdateStates because the Value might have caused the
            // control to change ValueStates.
            ctl.UpdateStates(true);

            // Call OnValueChanged to raise the ValueChanged event.
            ctl.OnValueChanged(
                new ValueChangedEventArgs(NumericUpDown.ValueChangedEvent,
                    newValue));
        }

        public static readonly RoutedEvent ValueChangedEvent =
            EventManager.RegisterRoutedEvent("ValueChanged", RoutingStrategy.Direct,
                          typeof(ValueChangedEventHandler), typeof(NumericUpDown));

        public event ValueChangedEventHandler ValueChanged
        {
            add { AddHandler(ValueChangedEvent, value); }
            remove { RemoveHandler(ValueChangedEvent, value); }
        }

        protected virtual void OnValueChanged(ValueChangedEventArgs e)
        {
            // Raise the ValueChanged event so applications can be alerted
            // when Value changes.
            RaiseEvent(e);
        }

        private void UpdateStates(bool useTransitions)
        {
            if (Value >= 0)
            {
                VisualStateManager.GoToState(this, "Positive", useTransitions);
            }
            else
            {
                VisualStateManager.GoToState(this, "Negative", useTransitions);
            }

            if (IsFocused)
            {
                VisualStateManager.GoToState(this, "Focused", useTransitions);
            }
            else
            {
                VisualStateManager.GoToState(this, "Unfocused", useTransitions);
            }
        }

        public override void OnApplyTemplate()
        {
            UpButtonElement = GetTemplateChild("UpButton") as RepeatButton;
            DownButtonElement = GetTemplateChild("DownButton") as RepeatButton;
            TextBox oldText = textElement;
            textElement = GetTemplateChild("TextBlock") as TextBox;   //保留模板内TextBox引用，供回车提交时取当前文本
            //回车提交直接挂到模板TextBox（输入发生地），不依赖事件路由能到达控件层；
            //ToolBar焦点作用域/溢出弹层等场景下祖先级路由不可靠，挂控件上会时灵时不灵
            if (!ReferenceEquals(oldText, textElement))
            {
                if (oldText != null) oldText.PreviewKeyDown -= TextElement_PreviewKeyDown;
                if (textElement != null) textElement.PreviewKeyDown += TextElement_PreviewKeyDown;
            }

            UpdateStates(false);
        }

        private TextBox textElement;

        private void TextElement_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            TryCommitOnEnter(e);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            //焦点停在控件自身（未落入文本框）时的兜底通道；若控件层已处理（e.Handled）TextBox层会自动跳过，不会重复提交
            TryCommitOnEnter(e);
        }

        private void TryCommitOnEnter(KeyEventArgs e)
        {
            //不走UpdateSource()：提交的是模板绑定当前文本，焦点被抢时永远是旧文本（曾表现为回车归0）；
            //也不用UpdateSourceTrigger=PropertyChanged：边打字边提交会产生脏中间态（输入60中途被>59归0回写）。
            if (e.Key != Key.Enter || e.Handled || textElement == null) return;
            int parsed;
            if (int.TryParse(textElement.Text, out parsed))
            {
                Value = parsed;   //DP回调同步触发ValueChanged，越界值会被业务端改成0
            }
            //不能用textElement.Text=...本地回写：本地值会永久破坏模板里Text↔Value的双向绑定（失焦提交通道跟着失效）；
            //改用UpdateTarget从当前权威Value刷新显示，非法/越界文本同步还原
            BindingExpression be = textElement.GetBindingExpression(TextBox.TextProperty);
            if (be != null) be.UpdateTarget();
            else textElement.Text = Value.ToString();
            e.Handled = true;     //阻止回车再被主窗口全局快捷键系统消费
        }

        private RepeatButton downButtonElement;

        private RepeatButton DownButtonElement
        {
            get
            {
                return downButtonElement;
            }

            set
            {
                if (downButtonElement != null)
                {
                    downButtonElement.Click -=
                        new RoutedEventHandler(downButtonElement_Click);
                }
                downButtonElement = value;

                if (downButtonElement != null)
                {
                    downButtonElement.Click +=
                        new RoutedEventHandler(downButtonElement_Click);
                }
            }
        }

        void downButtonElement_Click(object sender, RoutedEventArgs e)
        {
            Value--;
            if (Value < 0) Value = 0;
        }

        private RepeatButton upButtonElement;

        private RepeatButton UpButtonElement
        {
            get
            {
                return upButtonElement;
            }

            set
            {
                if (upButtonElement != null)
                {
                    upButtonElement.Click -=
                        new RoutedEventHandler(upButtonElement_Click);
                }
                upButtonElement = value;

                if (upButtonElement != null)
                {
                    upButtonElement.Click +=
                        new RoutedEventHandler(upButtonElement_Click);
                }
            }
        }

        void upButtonElement_Click(object sender, RoutedEventArgs e)
        {
            Value++;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            //把键盘焦点继续交给模板内的TextBox：否则焦点停在控件上，
            //键入的字符不会进入文本框，回车提交时拿到的永远是旧文本
            if (textElement != null && !textElement.IsKeyboardFocused)
            {
                textElement.Focus();
            }
        }


        protected override void OnGotFocus(RoutedEventArgs e)
        {
            base.OnGotFocus(e);
            UpdateStates(true);
        }

        protected override void OnLostFocus(RoutedEventArgs e)
        {
            base.OnLostFocus(e);
            UpdateStates(true);
        }
    }

    public delegate void ValueChangedEventHandler(object sender, ValueChangedEventArgs e);

    public class ValueChangedEventArgs : RoutedEventArgs
    {
        private int _value;

        public ValueChangedEventArgs(RoutedEvent id, int num)
        {
            _value = num;
            RoutedEvent = id;
        }

        public int Value
        {
            get { return _value; }
        }
    }
}
