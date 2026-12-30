using System;
using System.Collections.Generic;
using System.ComponentModel;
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
using System.Windows.Shapes;
using WarpKnittingCAD.pages;
// persistence is kept in-memory only (no file IO)

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// ProcessData.xaml 的交互逻辑
    /// </summary>
    public partial class ProcessDataWindow : Window, INotifyPropertyChanged
    {
        private MainWindow mainWindow;

        // In-memory cache for the dialog's temporary data (not persisted to disk)
        private static ProcessDataDto _cachedDto;

        private string _productName; // 产品名
        private string _designer; // 设计人
        private string _gauge; // 机号
        private string _patternHeight; // 花高
        private string _finishedPatternHeight; // 成品花高
        private string _runningWaleDensity; // 机上纵密
        private string _finishedWaleDensity; // 成品纵密
        private string _totalProduction; // 生产总量
        private string _fabricWeight; // 克重
        private string _workingNeedles; // 工作针数
        private string _designNo; // 设计号
        private string _customer; // 客户
        private string _machineWidth; // 机宽
        private string _patternWidth; // 花宽
        private string _finishedPatternWidth; // 成品花宽
        private string _runningCourseDensity; // 机上横密
        private string _finishedCourseDensity; // 成品横密
        private string _dropLength; // 落布米长
        private string _output; // 产量
        private string _date; // 日期
        private string _machineModel; // 机型
        private string _machineSpeed; // 机速
        private string _fabricWidth; // 幅宽
        private string _numberOfPanels; // 幅数
        private string _widthwiseShrinkage; // 横向缩率
        private string _greyFabricWidth; // 毛坯幅宽
        private string _greyFabricWeight; // 毛坯克重
        private string _efficiency; // 效率

        public string ProductName { get => _productName; set { _productName = value; OnPropertyChanged(nameof(ProductName)); } }
        public string Designer { get => _designer; set { _designer = value; OnPropertyChanged(nameof(Designer)); } }
        public string Gauge { get => _gauge; set { _gauge = value; OnPropertyChanged(nameof(Gauge)); } }
        public string PatternHeight { get => _patternHeight; set { _patternHeight = value; OnPropertyChanged(nameof(PatternHeight)); } }
        public string FinishedPatternHeight { get => _finishedPatternHeight; set { _finishedPatternHeight = value; OnPropertyChanged(nameof(FinishedPatternHeight)); } }
        public string RunningWaleDensity { get => _runningWaleDensity; set { _runningWaleDensity = value; OnPropertyChanged(nameof(RunningWaleDensity)); } }
        public string FinishedWaleDensity { get => _finishedWaleDensity; set { _finishedWaleDensity = value; OnPropertyChanged(nameof(FinishedWaleDensity)); } }
        public string TotalProduction { get => _totalProduction; set { _totalProduction = value; OnPropertyChanged(nameof(TotalProduction)); } }
        public string FabricWeight { get => _fabricWeight; set { _fabricWeight = value; OnPropertyChanged(nameof(FabricWeight)); } }
        public string WorkingNeedles { get => _workingNeedles; set { _workingNeedles = value; OnPropertyChanged(nameof(WorkingNeedles)); } }
        public string DesignNo { get => _designNo; set { _designNo = value; OnPropertyChanged(nameof(DesignNo)); } }
        public string Customer { get => _customer; set { _customer = value; OnPropertyChanged(nameof(Customer)); } }
        public string MachineWidth { get => _machineWidth; set { _machineWidth = value; OnPropertyChanged(nameof(MachineWidth)); } }
        public string PatternWidth { get => _patternWidth; set { _patternWidth = value; OnPropertyChanged(nameof(PatternWidth)); } }
        public string FinishedPatternWidth { get => _finishedPatternWidth; set { _finishedPatternWidth = value; OnPropertyChanged(nameof(FinishedPatternWidth)); } }
        public string RunningCourseDensity { get => _runningCourseDensity; set { _runningCourseDensity = value; OnPropertyChanged(nameof(RunningCourseDensity)); } }
        public string FinishedCourseDensity { get => _finishedCourseDensity; set { _finishedCourseDensity = value; OnPropertyChanged(nameof(FinishedCourseDensity)); } }
        public string DropLength { get => _dropLength; set { _dropLength = value; OnPropertyChanged(nameof(DropLength)); } }
        public string Output { get => _output; set { _output = value; OnPropertyChanged(nameof(Output)); } }
        public string Date { get => _date; set { _date = value; OnPropertyChanged(nameof(Date)); } }
        public string MachineModel { get => _machineModel; set { _machineModel = value; OnPropertyChanged(nameof(MachineModel)); } }
        public string MachineSpeed { get => _machineSpeed; set { _machineSpeed = value; OnPropertyChanged(nameof(MachineSpeed)); } }
        public string FabricWidth { get => _fabricWidth; set { _fabricWidth = value; OnPropertyChanged(nameof(FabricWidth)); } }
        public string NumberOfPanels { get => _numberOfPanels; set { _numberOfPanels = value; OnPropertyChanged(nameof(NumberOfPanels)); } }
        public string WidthwiseShrinkage { get => _widthwiseShrinkage; set { _widthwiseShrinkage = value; OnPropertyChanged(nameof(WidthwiseShrinkage)); } }
        public string GreyFabricWidth { get => _greyFabricWidth; set { _greyFabricWidth = value; OnPropertyChanged(nameof(GreyFabricWidth)); } }
        public string GreyFabricWeight { get => _greyFabricWeight; set { _greyFabricWeight = value; OnPropertyChanged(nameof(GreyFabricWeight)); } }
        public string Efficiency { get => _efficiency; set { _efficiency = value; OnPropertyChanged(nameof(Efficiency)); } }

        public ProcessDataWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            this.DataContext = this;
            this.mainWindow = mainWindow;
            this.Owner = mainWindow;

            TryLoadSavedData();
            LoadData();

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

        private void LoadData()
        {
            ProductName = mainWindow.productName;
            Date = DateTime.Now.ToString("yyyy-MM-dd");
            Designer = "";
            Gauge = mainWindow.machineGauge;
            PatternHeight = mainWindow.newPtnHeight.ToString();
            RunningWaleDensity = mainWindow.verDensity.ToString();
            PatternWidth = mainWindow.newPtnWidth.ToString();
            RunningCourseDensity = mainWindow.horDensity.ToString();
            MachineModel = mainWindow.machineName;
            FabricWidth = mainWindow.totalBmpWidth.ToString();

            List<(int ptnWidth, int ptnHeight)> panelsNum = mainWindow.jacSize.ToList();
            panelsNum.RemoveAll(p => p.Item1 == 0);
            NumberOfPanels = panelsNum.Count.ToString();

            //FinishedPatternHeight//成品花高
            //FinishedWaleDensity // 成品纵密
            //TotalProduction//生产总量
            //FabricWeight //克重
            //WorkingNeedles //工作针数
            //DesignNo//设计号
            //Customer;//客户
            //MachineWidth//机宽
            //FinishedPatternWidth
            //FinishedCourseDensity
            //DropLength
            //Output
            //MachineSpeed
            //WidthwiseShrinkage
            //GreyFabricWidth
            //Efficiency
        }

        private void ClearData_Click(object sender, RoutedEventArgs e)
        {

            Date = string.Empty;
            Designer = string.Empty;
            FinishedPatternHeight = string.Empty;
            FinishedWaleDensity = string.Empty;
            TotalProduction = string.Empty;
            FabricWeight = string.Empty;
            WorkingNeedles = string.Empty;
            DesignNo = string.Empty;
            Customer = string.Empty;
            MachineWidth = string.Empty;
            FinishedPatternWidth = string.Empty;
            FinishedCourseDensity = string.Empty;
            DropLength = string.Empty;
            Output = string.Empty;
            MachineSpeed = string.Empty;
            WidthwiseShrinkage = string.Empty;
            GreyFabricWidth = string.Empty;
            GreyFabricWeight = string.Empty;
            Efficiency = string.Empty;
        }

        private void PrintPreviewBtn_Click(object sender, RoutedEventArgs e)
        {
            PreviewWindow previewWindow = new PreviewWindow(mainWindow, this);
            previewWindow.Show();
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SaveData();
            }
            catch
            {
                // Ignore save failures silently to avoid blocking the UI.
            }

            //this.DialogResult = true;
            this.Close();
        }

        private void SaveData()
        {
            // Keep data in-memory only
            var dto = new ProcessDataDto()
            {
                ProductName = this.ProductName,
                Designer = this.Designer,
                Gauge = this.Gauge,
                PatternHeight = this.PatternHeight,
                FinishedPatternHeight = this.FinishedPatternHeight,
                RunningWaleDensity = this.RunningWaleDensity,
                FinishedWaleDensity = this.FinishedWaleDensity,
                TotalProduction = this.TotalProduction,
                FabricWeight = this.FabricWeight,
                WorkingNeedles = this.WorkingNeedles,
                DesignNo = this.DesignNo,
                Customer = this.Customer,
                MachineWidth = this.MachineWidth,
                PatternWidth = this.PatternWidth,
                FinishedPatternWidth = this.FinishedPatternWidth,
                RunningCourseDensity = this.RunningCourseDensity,
                FinishedCourseDensity = this.FinishedCourseDensity,
                DropLength = this.DropLength,
                Output = this.Output,
                Date = this.Date,
                MachineModel = this.MachineModel,
                MachineSpeed = this.MachineSpeed,
                FabricWidth = this.FabricWidth,
                NumberOfPanels = this.NumberOfPanels,
                WidthwiseShrinkage = this.WidthwiseShrinkage,
                GreyFabricWidth = this.GreyFabricWidth,
                GreyFabricWeight = this.GreyFabricWeight,
                Efficiency = this.Efficiency
            };

            _cachedDto = dto;
        }

        private void TryLoadSavedData()
        {
            if (_cachedDto == null) return;

            var dto = _cachedDto;
            ProductName = dto.ProductName ?? ProductName;
            Designer = dto.Designer ?? Designer;
            Gauge = dto.Gauge ?? Gauge;
            PatternHeight = dto.PatternHeight ?? PatternHeight;
            FinishedPatternHeight = dto.FinishedPatternHeight ?? FinishedPatternHeight;
            RunningWaleDensity = dto.RunningWaleDensity ?? RunningWaleDensity;
            FinishedWaleDensity = dto.FinishedWaleDensity ?? FinishedWaleDensity;
            TotalProduction = dto.TotalProduction ?? TotalProduction;
            FabricWeight = dto.FabricWeight ?? FabricWeight;
            WorkingNeedles = dto.WorkingNeedles ?? WorkingNeedles;
            DesignNo = dto.DesignNo ?? DesignNo;
            Customer = dto.Customer ?? Customer;
            MachineWidth = dto.MachineWidth ?? MachineWidth;
            PatternWidth = dto.PatternWidth ?? PatternWidth;
            FinishedPatternWidth = dto.FinishedPatternWidth ?? FinishedPatternWidth;
            RunningCourseDensity = dto.RunningCourseDensity ?? RunningCourseDensity;
            FinishedCourseDensity = dto.FinishedCourseDensity ?? FinishedCourseDensity;
            DropLength = dto.DropLength ?? DropLength;
            Output = dto.Output ?? Output;
            Date = dto.Date ?? Date;
            MachineModel = dto.MachineModel ?? MachineModel;
            MachineSpeed = dto.MachineSpeed ?? MachineSpeed;
            FabricWidth = dto.FabricWidth ?? FabricWidth;
            NumberOfPanels = dto.NumberOfPanels ?? NumberOfPanels;
            WidthwiseShrinkage = dto.WidthwiseShrinkage ?? WidthwiseShrinkage;
            GreyFabricWidth = dto.GreyFabricWidth ?? GreyFabricWidth;
            GreyFabricWeight = dto.GreyFabricWeight ?? GreyFabricWeight;
            Efficiency = dto.Efficiency ?? Efficiency;


        }

        [Serializable]
        public class ProcessDataDto
        {
            public string ProductName { get; set; }
            public string Designer { get; set; }
            public string Gauge { get; set; }
            public string PatternHeight { get; set; }
            public string FinishedPatternHeight { get; set; }
            public string RunningWaleDensity { get; set; }
            public string FinishedWaleDensity { get; set; }
            public string TotalProduction { get; set; }
            public string FabricWeight { get; set; }
            public string WorkingNeedles { get; set; }
            public string DesignNo { get; set; }
            public string Customer { get; set; }
            public string MachineWidth { get; set; }
            public string PatternWidth { get; set; }
            public string FinishedPatternWidth { get; set; }
            public string RunningCourseDensity { get; set; }
            public string FinishedCourseDensity { get; set; }
            public string DropLength { get; set; }
            public string Output { get; set; }
            public string Date { get; set; }
            public string MachineModel { get; set; }
            public string MachineSpeed { get; set; }
            public string FabricWidth { get; set; }
            public string NumberOfPanels { get; set; }
            public string WidthwiseShrinkage { get; set; }
            public string GreyFabricWidth { get; set; }
            public string GreyFabricWeight { get; set; }
            public string Efficiency { get; set; }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        #region INotifyPropertyChanged
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        #endregion

        private void SetDrawingIn_Click(object sender, RoutedEventArgs e)
        {
            mainWindow.GetDrawingInTable(mainWindow.combPaths);
            // 穿经表保存真实数据；「使用=0 → 显示 0」的掩码在 DrawingInPage 视图层做，不改 MainWindow.DrawingInTable
            SmallSettingWindow settingWindow = new SmallSettingWindow(mainWindow);
            settingWindow.ShowDrawingInPage(mainWindow.DrawingInTable);
            settingWindow.ShowDialog();
        }

        private void SetWarpRunIn_Click(object sender, RoutedEventArgs e)
        {
            //页面实例由 ShowWarpRunInPage 内部创建，此处不再先 new 一个丢掉
            SmallSettingWindow settingWindow = new SmallSettingWindow(mainWindow);
            settingWindow.ShowWarpRunInPage();
            settingWindow.ShowDialog();
        }
    }
}
