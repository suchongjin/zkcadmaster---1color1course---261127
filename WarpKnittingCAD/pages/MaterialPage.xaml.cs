using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
//using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.Util;

namespace WarpKnittingCAD.pages
{
    /// <summary>
    /// MaterialPage.xaml 的交互逻辑
    /// </summary>
    public partial class MaterialPage : Page
    {
        // 数据源
        MainWindow mainWindow;
        //DataTable dataTable;
        private List<long> editMaterialCharacteristicsIds = new List<long>();
        private List<long> addMaterialCharacteristicsIds = new List<long>();
        public List<ColorItem> ColorItems { get; set; }
        // 临时存储右键点击的行（解决ContextMenuEventArgs无位置的问题）
        private DataGridRow _rightClickedRow;
        public List<string> Materialspecifications { get; set; }
        public MaterialPage(MainWindow mainWin)
        {
            mainWindow = mainWin;
            InitializeComponent();
            GetColorItems();
            Materialspecifications = Loadspecifications();
        }

        private List<string> Loadspecifications()
        {
            return new List<string>
    {
        // 单丝
        "30D单丝", "40D单丝", "50D单丝",
        "0.08毫米单丝", "0.09毫米单丝", "0.10毫米单丝", "0.11毫米单丝", "0.12毫米单丝",
        
        // 涤纶低弹
        "50D涤纶低弹", "75D涤纶低弹", "100D涤纶低弹", "150D涤纶低弹", "200D涤纶低弹", "300D涤纶低弹",
        
        // 涤纶有光
        "50D涤纶有光", "75D涤纶有光", "100D涤纶有光", "150D涤纶有光", "200D涤纶有光", "300D涤纶有光",
        
        // 涤纶半光
        "50D涤纶半光", "68D涤纶半光", "75D涤纶半光", "100D涤纶半光", "150D涤纶半光", "200D涤纶半光", "300D涤纶半光",
        
        // 锦纶
        "40D锦纶", "70D锦纶", "140D锦纶", "200D锦纶", "280D锦纶"
    };
        }

        // 颜色块点击事件（核心）
        private void ColorBorder_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // 获取点击的Border控件
            var border = sender as Border;
            if (border == null) return;

            // 获取当前行的ColorItem数据
            var item = border.Tag as ColorItem;
            if (item == null) return;

            // 弹出颜色选择对话框
            using (System.Windows.Forms.ColorDialog colorDialog = new System.Windows.Forms.ColorDialog())
            {
                // 设置初始颜色（将WPF的Brush转换为WinForms的Color）
                if (item.SelectedColor is SolidColorBrush brush)
                {
                    System.Drawing.Color initialColor = System.Drawing.Color.FromArgb(
                        brush.Color.A,
                        brush.Color.R,
                        brush.Color.G,
                        brush.Color.B);
                    colorDialog.Color = initialColor;
                }

                // 显示对话框并判断是否选择了颜色
                if (colorDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    // 将选择的颜色转换为WPF的Brush
                    var selectedBrush = new SolidColorBrush(
                        Color.FromArgb(
                            colorDialog.Color.A,
                            colorDialog.Color.R,
                            colorDialog.Color.G,
                            colorDialog.Color.B));

                    // 更新数据（自动刷新UI，因为ColorItem实现了INotifyPropertyChanged）
                    item.SelectedColor = selectedBrush;
                    item.MaterialColor = $"#{colorDialog.Color.R:X2}{colorDialog.Color.G:X2}{colorDialog.Color.B:X2}";
                    if (!editMaterialCharacteristicsIds.Contains(item.ID))
                    {
                        editMaterialCharacteristicsIds.Add(item.ID);
                    }

                }
            }
        }

        private void AddMaterial_Click(object sender, RoutedEventArgs e)
        {
            #region 获取插入数据库的ID
            var addMaterialCharacteristics = new MaterialCharacteristics();
            addMaterialCharacteristics.InitEntityWithId();
            long addID = addMaterialCharacteristics.Id;
            addMaterialCharacteristicsIds.Add(addMaterialCharacteristics.Id);
            #endregion
            BrushConverter converter = new BrushConverter();
            SolidColorBrush brushcolir = (SolidColorBrush)converter.ConvertFrom("#FFFFFF");
            var addColorItems = new ColorItem()
            {
                ID = addID,
                MaterialName = "",
                SelectedColor = brushcolir,
                MaterialColor = "#FFFFFF",
                Dtex = 100,
                MaterialFineness = 0,
                MaterialTension = 1,
                MaterialSpecifications = "规格",
                Elongation = 0,
                MaterialRatio = 0,
                Weight = 0
            };
            ColorItems.Add(addColorItems);
            MaterialGrid.ItemsSource = null;
            MaterialGrid.ItemsSource = ColorItems;



            //{
            //    MaterialName = "Q",
            //    MaterialColor = "#FFFFFF",
            //    dtex = 100,
            //    MaterialFineness = 0,
            //    MaterialTension = 1,
            //    MaterialSpecifications = "规格",
            //    Elongation = 0,
            //    MaterialRatio = 0,
            //    Weight = 0
            //};
            //addMaterialCharacteristics.InitEntityWithId();
            //mainWindow._db.Insertable(addMaterialCharacteristics).ExecuteCommand();
            //GetColorItems();

        }

        private void DeleteMaterial_Click(object sender, RoutedEventArgs e)
        {
            var item = MaterialGrid.SelectedItem as ColorItem;
            if (item != null && !editMaterialCharacteristicsIds.Contains(item.ID))
            {
                mainWindow._db.Deleteable<MaterialCharacteristics>().Where(a => a.Id == item.ID).ExecuteCommand();
                editMaterialCharacteristicsIds.Add(item.ID);
            }
            ColorItems.Remove(item);
            MaterialGrid.ItemsSource = null;
            MaterialGrid.ItemsSource = ColorItems;
        }

        private void Save_M_Click(object sender, RoutedEventArgs e)
        {
            // 先提交正在编辑的行：改完值直接点「保存」时焦点可能还没离开编辑控件，不提交则值回写不到 ColorItem。
            MaterialGrid.CommitEdit(DataGridEditingUnit.Row, true);
            List<MaterialCharacteristics> editMaterialCharacteristicsList = new List<MaterialCharacteristics>();
            List<MaterialCharacteristics> addMaterialCharacteristicsList = new List<MaterialCharacteristics>();
            foreach (var MaterialCharacteristics in MaterialGrid.ItemsSource)
            {
                var item = MaterialCharacteristics as ColorItem;
                MaterialCharacteristics materialCharacteristics = new MaterialCharacteristics()
                {
                    Id = item.ID,
                    MaterialName = item.MaterialName,
                    MaterialColor = item.MaterialColor,
                    dtex = item.Dtex,
                    MaterialFineness = item.MaterialFineness,
                    MaterialTension = item.MaterialTension,
                    MaterialSpecifications = item.MaterialSpecifications,
                    Elongation = item.Elongation,
                    MaterialRatio = item.MaterialRatio,
                    Weight = item.Weight
                };
                //旧写法只更新 editMaterialCharacteristicsIds 里的行，而该名单仅由「点颜色块/双击行/删除」三处写入，
                //在单元格里改规格或文本列从不进名单 → 保存被跳过、重开回到旧值（用户 2026-12-14 实测）。
                //改为全量落库：新行插入，其余行一律更新（ColorItem 由库里加载，未改行回写同值无害）。
                if (addMaterialCharacteristicsIds.Contains(item.ID))
                {
                    addMaterialCharacteristicsList.Add(materialCharacteristics);
                }
                else
                {
                    editMaterialCharacteristicsList.Add(materialCharacteristics);
                }
            }
            int resultedit = mainWindow._db.Updateable(editMaterialCharacteristicsList).ExecuteCommand();
            int resultadd = mainWindow._db.Insertable(addMaterialCharacteristicsList).ExecuteCommand();
            if (resultedit + resultadd > 0)
            {
                System.Windows.MessageBox.Show((string)Application.Current.FindResource("SaveSuccess"));
                editMaterialCharacteristicsIds.Clear();
            }
            ((Window)this.Parent).Close();
        }

        private void MaterialDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 只读模式直接返回
            if (MaterialGrid.IsReadOnly) return;

            // 获取被编辑行的Id
            var item = MaterialGrid.SelectedItem as ColorItem;
            if (item != null && !editMaterialCharacteristicsIds.Contains(item.ID))
            {
                editMaterialCharacteristicsIds.Add(item.ID);

            }

        }

        private void GetColorItems()
        {
            var materials = mainWindow._db.Queryable<MaterialCharacteristics>().ToList();
            ColorItems = new List<ColorItem>();
            foreach (var material in materials)
            {
                BrushConverter converter = new BrushConverter();
                // ConvertFrom返回object，强制转换为SolidColorBrush
                if (material.MaterialColor == "")
                {
                    material.MaterialColor = "#FFFFFF";
                }
                SolidColorBrush brushcolir = (SolidColorBrush)converter.ConvertFrom(material.MaterialColor);
                ColorItems.Add(new ColorItem()
                {
                    ID = material.Id,
                    MaterialName = material.MaterialName,
                    SelectedColor = brushcolir,
                    MaterialColor = material.MaterialColor,
                    Dtex = material.dtex,
                    MaterialFineness = material.MaterialFineness,
                    MaterialTension = material.MaterialTension,
                    MaterialSpecifications = material.MaterialSpecifications,
                    Elongation = material.Elongation,
                    MaterialRatio = material.MaterialRatio,
                    Weight = material.Weight
                });
            }


            // 绑定数据源到DataGrid
            MaterialGrid.ItemsSource = ColorItems;
        }

        private void DataGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            // 如果没有右键点击到有效行，关闭菜单
            if (_rightClickedRow == null)
            {
                e.Handled = true; // 阻止菜单打开
                return;
            }

            // 控制删除按钮是否可用（有选中行则启用）
            deleteMenuItem.IsEnabled = MaterialGrid.SelectedItem != null;
        }
        // 辅助方法：查找视觉树中的父元素（用于定位右键点击的行）
        private T FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            while (true)
            {
                // 获取父元素
                DependencyObject parentObject = VisualTreeHelper.GetParent(child);

                // 递归终止条件：无父元素 或 找到目标类型
                if (parentObject == null) return null;
                if (parentObject is T parent) return parent;

                // 继续向上查找
                child = parentObject;
            }
        }
        private void CancelMenuItem_Click(object sender, RoutedEventArgs e)
        {
            // 关闭上下文菜单
            dataGridContextMenu.IsOpen = false;
        }

        private void DataGrid_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var dataGrid = sender as System.Windows.Controls.DataGrid;
            if (dataGrid == null) return;

            // 获取右键点击的位置（这是MouseEventArgs的GetPosition方法，正常可用）
            Point clickPosition = e.GetPosition(dataGrid);
            // 查找点击位置对应的行
            _rightClickedRow = FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject);

            // 如果点击到行，选中该行；否则清空选中
            if (_rightClickedRow != null)
            {
                dataGrid.SelectedItem = _rightClickedRow.Item;
                e.Handled = true; // 避免系统默认右键行为
            }
            else
            {
                dataGrid.SelectedItem = null;
                _rightClickedRow = null;
            }
        }
    }
    // 数据实体类（实现INotifyPropertyChanged以支持数据绑定更新）
    public class ColorItem : System.ComponentModel.INotifyPropertyChanged
    {
        private long _id;
        private string _materialName;
        private Brush _selectedColor;
        private string _materialColor;
        private float _dtex;
        private float _materialFineness;
        private float _materialTension;
        private string _materialSpecifications;
        private float _elongation;
        private float _materialRatio;
        private float _weight;
        public long ID
        {
            get => _id;
            set { _id = value; OnPropertyChanged(nameof(ID)); }
        }
        public string MaterialName
        {
            get => _materialName;
            set { _materialName = value; OnPropertyChanged(nameof(MaterialName)); }
        }

        public Brush SelectedColor
        {
            get => _selectedColor;
            set { _selectedColor = value; OnPropertyChanged(nameof(SelectedColor)); }
        }

        public string MaterialColor
        {
            get => _materialColor;
            set { _materialColor = value; OnPropertyChanged(nameof(MaterialColor)); }
        }
        public float Dtex
        {
            get => _dtex;
            set { _dtex = value; OnPropertyChanged(nameof(Dtex)); }
        }
        public float MaterialFineness
        {
            get => _materialFineness;
            set { _materialFineness = value; OnPropertyChanged(nameof(MaterialFineness)); }
        }
        public float MaterialTension
        {
            get => _materialTension;
            set { _materialTension = value; OnPropertyChanged(nameof(MaterialTension)); }
        }
        public string MaterialSpecifications
        {
            get => _materialSpecifications;
            set { _materialSpecifications = value; OnPropertyChanged(nameof(MaterialSpecifications)); }
        }
        public float Elongation
        {
            get => _elongation;
            set { _elongation = value; OnPropertyChanged(nameof(Elongation)); }
        }
        public float MaterialRatio
        {
            get => _materialRatio;
            set { _materialRatio = value; OnPropertyChanged(nameof(MaterialRatio)); }
        }
        public float Weight
        {
            get => _weight;
            set { _weight = value; OnPropertyChanged(nameof(Weight)); }
        }
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        }
    }
}