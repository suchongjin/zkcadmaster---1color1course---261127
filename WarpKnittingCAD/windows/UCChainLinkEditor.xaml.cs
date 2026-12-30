using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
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
using System.Windows.Navigation;
using System.Windows.Shapes;
using WarpKnittingCAD.CombSClass;
//using static System.Windows.Forms.VisualStyles.VisualStyleElement;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// UCChainLinkEditor.xaml 的交互逻辑
    /// </summary>
    public partial class UCChainLinkEditor : UserControl
    {
        //combCanvas 全局静态由主窗口传递过来
        public ObservableCollection<TestItem> Items { get; set; }
        public MainWindow MainWindowc { get; set; }
        // 重新进入 3D 时复用同一批数据。重建梳栉或替换数码列表后需重新绑定。
        private readonly List<(CombLayerItem layer, List<(int, int)> track, int width)> boundLayers = new();
        public ObservableCollection<CombLayerItem> combCanvas;
        public UCChainLinkEditor()
        {
            
            //combCanvas = MainWindow.combCanvas;
            InitializeComponent();
            DataContext = this;
            //CreateBox(combCanvas);
            
        }
        public bool InitUI()
        {
            if (combCanvas == null || combCanvas.Count == 0 ||
                combCanvas.Any(layer => layer?.xCombTrack == null || layer.PathList == null))
            {
                EndUI();
                return false;
            }
            if (boundLayers.Count == combCanvas.Count && !boundLayers.Where((old, i) =>
                old.layer != combCanvas[i] || old.track != combCanvas[i].xCombTrack ||
                old.width != combCanvas[i].PathList.Count).Any())
                return true;

            EndUI();
            CreateBoxBinding(combCanvas);
            CreateCsCase(combCanvas);
            foreach (var layer in combCanvas)
                boundLayers.Add((layer, layer.xCombTrack, layer.PathList.Count));
            csDesignGrid.Visibility = Visibility.Visible;
            return true;
        }

        public void EndUI()
        {
            boundLayers.Clear();
            csDesignGrid.Visibility = Visibility.Collapsed;
            mainPanel.Children.Clear();
            Items = null;
            CsDesign.RowDefinitions.Clear();
            CsDesign.ColumnDefinitions.Clear();
            CsDesign.Children.Clear();
            BarName.Children.Clear();
        }

        private void CreateCsCase(ObservableCollection<CombLayerItem> combCanvas)
        {
            int width = combCanvas.Max(layer => layer.PathList.Count);
            var brushes = new Dictionary<Color, SolidColorBrush>();
            SolidColorBrush BrushFor(Color color)
            {
                if (!brushes.TryGetValue(color, out var brush))
                {
                    brush = new SolidColorBrush(color);
                    brush.Freeze();
                    brushes.Add(color, brush);
                }
                return brush;
            }
            for (int i = 0; i < combCanvas.Count; i++)
            {
                var layer = combCanvas[i];
                int count = layer.PathList.Count;
                var nodes = i < MainWindowc.basicCombSelects.Count ? MainWindowc.basicCombSelects[i].PathList : null;
                if (layer.isCS == null || layer.isCS.Count != count)
                {
                    layer.isCS = new List<bool>(count);
                    layer.brushList = new List<SolidColorBrush>(count);
                    // 原先这里补一句 layer.layerIsSHow = true：建层点都不写该字段（隐式 false），不补会被当成“隐藏”。
                    // 现在 CombLayerItem.layerIsSHow 默认已是 true，且已被用作机型「显示」列的落点，
                    // 再写 true 会把显示=0 的梳在打开链块编辑器时偷偷放回显示（下面的勾选框按它回显，见 L122）。
                    for (int col = 0; col < count; col++)
                    {
                        int colorIndex = nodes?.Count == count ? nodes[col].Color : i;
                        layer.isCS.Add(colorIndex != 200);
                        layer.brushList.Add(BrushFor(colorIndex >= 0 && colorIndex < combCanvas.Count
                            ? combCanvas[colorIndex].combColor : layer.combColor));
                    }
                }
                if (layer.brushList == null || layer.brushList.Count != count)
                    layer.brushList = Enumerable.Repeat(BrushFor(layer.combColor), count).ToList();
            }
            for (int i = 0; i <= combCanvas.Count; i++)
            {
                //生成行
                CsDesign.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
                ////生成行名
                if (i != combCanvas.Count)
                {
                    var checkBox = new CheckBox
                    {
                        Content = combCanvas[i].Name ?? "GB" + (i + 1),
                        Tag = i,
                        IsChecked = combCanvas[i].layerIsSHow,
                        Width = 40,
                        Height = 20,
                        Margin = new Thickness(10, 0, 0, 1),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        FontSize = 8
                    };
                    checkBox.Click += CheckBox_Click;
                    BarName.Children.Add(checkBox);
                }

                for (int j = 0; j < width; j++)
                {
                    //生成列
                    if (i == 0)
                    {
                        CsDesign.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(15) });

                    }
                    if (i == combCanvas.Count)
                    {
                        //生成列标题
                        var label1 = new Label
                        {
                            Content = j + 1,
                            Width = 20,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            FontSize = 9
                        };
                        CsDesign.Children.Add(label1);
                        Grid.SetRow(label1, i); // 设置行位置
                        Grid.SetColumn(label1, j); // 设置列位置
                    }
                    else
                    {
                        if (j >= combCanvas[i].PathList.Count) continue;
                        // 创建一个矩形作为色块
                        Rectangle colorBlock = new Rectangle
                        {
                            Width = 30,
                            Height = 20,
                            Margin = new Thickness(1),
                            Fill = combCanvas[i].brushList[j],
                            Opacity = combCanvas[i].isCS[j] ? 1 : 0.2
                        };
                        // 绑定鼠标单击和右击事件
                        colorBlock.MouseLeftButtonDown += ColorBlock_MouseLeftButtonDown;
                        colorBlock.MouseRightButtonDown += ColorBlock_MouseRightButtonDown;
                        CsDesign.Children.Add(colorBlock);

                        Grid.SetRow(colorBlock, i); // 设置行位置
                        Grid.SetColumn(colorBlock, j); // 设置列位置
                    }
                }
            }
        }

        private void CheckBox_Click(object sender, RoutedEventArgs e)
        {
            CheckBox checkBox = (CheckBox)sender;
            int row = (int)checkBox.Tag;
            if (checkBox.IsChecked == true)
            {
                //选中
                combCanvas[row].layerIsSHow = true;
            }
            else
            {
                combCanvas[row].layerIsSHow = false;
            }
            MainWindow.combCanvas = combCanvas;
            if(MainWindowc.Simulation_2DButton.IsChecked == true)
                MainWindowc.UpdateDraw2D();
            if (MainWindowc.Simulation3D.Visibility == Visibility.Visible)
                MainWindowc.UpdateDraw3D();
        }

        internal void RefreshThreading(int layer)
        {
            if (layer < 0 || layer >= boundLayers.Count || layer >= combCanvas.Count ||
                layer >= MainWindowc.basicCombSelects.Count || boundLayers[layer].layer != combCanvas[layer]) return;
            var nodes = MainWindowc.basicCombSelects[layer].PathList;
            var states = combCanvas[layer].isCS;
            if (nodes == null || states == null || states.Count != nodes.Count) return;
            for (int x = 0; x < nodes.Count; x++) states[x] = nodes[x].Color != 200;
            foreach (UIElement child in CsDesign.Children)
                if (child is Rectangle rect && Grid.GetRow(rect) == layer && Grid.GetColumn(rect) < states.Count)
                    rect.Opacity = states[Grid.GetColumn(rect)] ? 1 : 0.2;
        }

        internal void RefreshLaps(int layer)
        {
            if (layer < 0 || layer >= mainPanel.Children.Count || layer >= combCanvas.Count) return;
            var panel = (StackPanel)mainPanel.Children[layer];
            var grid = panel.Children.OfType<DataGrid>().First();
            var track = combCanvas[layer].xCombTrack;
            grid.ItemsSource = track.Select((pair, i) => new TestItem
                { Row = (i + 1).ToString(), A = pair.Item1, B = pair.Item2 }).ToList();
        }

        private void ColorBlock_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Rectangle rect = (Rectangle)sender;
            if (MainWindowc.GroundEditorActive)
            {
                MainWindowc.ToggleGroundNeedle(Grid.GetRow(rect), Grid.GetColumn(rect));
                return;
            }
            int row = Grid.GetRow(rect);
            int col = Grid.GetColumn(rect);
            if (rect.Opacity == 1)
            {
                rect.Opacity = 0.2;
                //修改穿纱情况               
                MainWindow.combCanvas[row].isCS[col] = false;
            }
            else
            {
                //修改穿纱情况               
                MainWindow.combCanvas[row].isCS[col] = true;
                rect.Opacity = 1;
            }
            //重绘图形

            if (MainWindowc.Simulation_2DButton.IsChecked == true) MainWindowc.UpdateDraw2D();
        }

        private void ColorBlock_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            Rectangle rect = (Rectangle)sender;
            if (rect != null)
            {
                System.Windows.Forms.ColorDialog colorDialog = new System.Windows.Forms.ColorDialog();
                if (colorDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    System.Drawing.Color selectedColor = colorDialog.Color;
                    SolidColorBrush selColor = new SolidColorBrush(Color.FromArgb(selectedColor.A, selectedColor.R,
                        selectedColor.G, selectedColor.B));
                    rect.Fill = selColor;
                    rect.Tag = selColor;
                    //修改颜色
                    MainWindow.combCanvas[Grid.GetRow(rect)].brushList[Grid.GetColumn(rect)] =
                       new SolidColorBrush(selColor.Color);

                }
            }
            if (MainWindowc.Simulation_2DButton.IsChecked == true) MainWindowc.UpdateDraw2D();
        }
        private void CreateBox(ObservableCollection<CombLayerItem> combCanvas)
        {
            for (int i = 0; i < combCanvas.Count; i++)
            {
                Items = new ObservableCollection<TestItem>();
                var stackPanel = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Margin = new Thickness(5)
                };

                var labelCaption = new Label
                {
                    Width = 40,
                    Content = "GB" + (i + 1),
                    Margin = new Thickness(5, 0, 0, 0),
                    BorderThickness = new Thickness(0)

                };
                //ColorConverter converter = new ColorConverter();
                var label = new Label
                {
                    Width = 30,
                    Height = 20,
                    Background = new SolidColorBrush(combCanvas[i].combColor)
                };

                var dataGrid = new DataGrid
                {
                    Width = 80,
                    Height = 160,
                    ItemsSource = Items,
                    CanUserAddRows = false,
                    CanUserDeleteRows = false,
                    CanUserSortColumns = false,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    AutoGenerateColumns = false,
                    Margin = new Thickness(5)
                };
                // 设置表头
                dataGrid.Columns.Add(new DataGridTextColumn { Header = "R", Binding = new System.Windows.Data.Binding("Row") });
                dataGrid.Columns.Add(new DataGridTextColumn { Header = "A", Binding = new System.Windows.Data.Binding("A") });
                dataGrid.Columns.Add(new DataGridTextColumn { Header = "B", Binding = new System.Windows.Data.Binding("B") });

                for (int j = 0; j < combCanvas[i].xCombTrack.Count; j++)
                {
                    Items.Add(new TestItem
                    {
                        Row = (j + 1).ToString(),
                        A = combCanvas[i].xCombTrack[j].Item1,
                        B = combCanvas[i].xCombTrack[j].Item2
                    });
                }
                stackPanel.Children.Add(labelCaption);
                stackPanel.Children.Add(label);
                stackPanel.Children.Add(dataGrid);
                mainPanel.Children.Add(stackPanel);

            }

        }
        private void CreateBoxBinding(ObservableCollection<CombLayerItem> combCanvas)
        {
            if (combCanvas == null) return;
            for (int i = 0; i < combCanvas.Count; i++)
            {

                Items = new ObservableCollection<TestItem>();
                var stackPanel = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Margin = new Thickness(5)
                };

                var labelCaption = new Label
                {
                    Width = 40,
                    Content = combCanvas[i].Name ?? "GB" + (i + 1),
                    Margin = new Thickness(5, 0, 0, 0),
                    BorderThickness = new Thickness(0)

                };
                //ColorConverter converter = new ColorConverter();
                //var label = new Label
                //{
                //    Width = 30,
                //    Height = 20,
                //    Background = new SolidColorBrush(combCanvas[i].combColor)
                //};

                var dataGrid = new DataGrid
                {
                    Width = 80,
                    Height = 160,
                    ItemsSource = Items,
                    CanUserAddRows = false,
                    CanUserDeleteRows = false,
                    CanUserSortColumns = false,
                    CanUserReorderColumns = false,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    AutoGenerateColumns = false,
                    Margin = new Thickness(5),
                    Tag = i
                };
                // 设置表头
                dataGrid.Columns.Add(new DataGridTextColumn { Header = "R", IsReadOnly = true, Binding = new System.Windows.Data.Binding("Row") });
                dataGrid.Columns.Add(new DataGridTextColumn { Header = "A", Binding = new System.Windows.Data.Binding("A") });
                dataGrid.Columns.Add(new DataGridTextColumn { Header = "B", Binding = new System.Windows.Data.Binding("B") });

                for (int j = 0; j < combCanvas[i].xCombTrack.Count; j++)
                {
                    Items.Add(new TestItem
                    {
                        Row = (j + 1).ToString(),
                        A = combCanvas[i].xCombTrack[j].Item1,
                        B = combCanvas[i].xCombTrack[j].Item2
                    });
                }
                // 添加 CellEditEnding 事件处理程序
                dataGrid.CellEditEnding += OnCellEditEnding;
                // 设置 ItemsSource
                //dataGrid.ItemsSource = combCanvas[i].xCombTrack;
                stackPanel.Children.Add(labelCaption);
                //stackPanel.Children.Add(label);
                stackPanel.Children.Add(dataGrid);
                mainPanel.Children.Add(stackPanel);

            }
        }
        private void OnCellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit || !(e.EditingElement is TextBox box)) return;
            int layer = (int)((DataGrid)sender).Tag;
            int pair = e.Row.GetIndex();
            if (!int.TryParse(box.Text, out int value)) { e.Cancel = true; return; }
            bool first = e.Column.DisplayIndex == 1;
            if (MainWindowc.GroundEditorActive)
            {
                e.Cancel = !MainWindowc.SetGroundLap(layer, pair, first, value);
                return;
            }
            var old = combCanvas[layer].xCombTrack[pair];
            combCanvas[layer].xCombTrack[pair] = first ? (value, old.Item2) : (old.Item1, value);
            if (MainWindowc.Simulation_2DButton.IsChecked == true) MainWindowc.UpdateDraw2D();
        }
    }
    public class TestItem
    {
        public string Row { get; set; }
        public int A { get; set; }
        public int B { get; set; }
    }
}
