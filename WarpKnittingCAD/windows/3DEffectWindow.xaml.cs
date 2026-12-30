using CefSharp;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace WarpKnittingCAD
{
    /// <summary>
    /// _3DEffectWindow.xaml 的交互逻辑
    /// </summary>
    public partial class _3DEffectWindow : Window
    {
        MainWindow MainWindow;

        public _3DEffectWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            this.Owner = mainWindow;
            MainWindow = mainWindow;

            Browser.Address = "address://embedded/combsimulation.html";
            Browser.ExecuteScriptAsyncWhenPageLoaded("document.oncontextmenu = function() { return false; };");//禁用右键菜单
            //OutputData();

            Browser.LoadingStateChanged += (sender, args) =>
            {
                if (args.IsLoading == false)
                    OutputData();//传数据生成
            };
        }
        //传花梳数据
        private void OutputData()
        {
            List<string> datas = new List<string>();
            List<string> names = new List<string>();
            List<List<int>> target = new List<List<int>>();

            for (int i = 0; i < MainWindow.combCanvas.Count; i++)//每种线
            {
                if (MainWindow.basicCombSelects[i].PathList == null) 
                {
                    continue;
                }
                string data = "";
                int offset = MainWindow.combCanvas[i].lappingOffset;
                foreach ((int, int) item in MainWindow.combCanvas[i].xCombTrack)//每节
                    data += string.Format("{0}—{1}/", item.Item1 - offset, item.Item2 - offset);
                data += "/";
                datas.Add(data);
                names.Add(MainWindow.basicCombSelects[i].Name);

                target.Add(new List<int>());
                int xcount = MainWindow.basicCombSelects[i].PathList.Count;
                for (int index = 0; index < xcount; index++)
                {
                    if (MainWindow.basicCombSelects[i].PathList[index].Color != 200)
                        target[i].Add(xcount - index - 1);
                }
            }
            CombInformation combInformation = new CombInformation() 
            { 
                datas = datas, 
                names = names, 
                target = target, 
                width = MainWindow.totalBmpWidth 
            };
            //Console.WriteLine(JsonConvert.SerializeObject(combInformation));
            Browser.ExecuteScriptAsyncWhenPageLoaded(String.Format("DataInfor({0})", JsonConvert.SerializeObject(combInformation)));
        }
        public class CombInformation
        {
            public List<string> datas;
            public List<string> names;
            public List<List<int>> target;
            public int width;
        }
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            Browser.Dispose();
            IntPtr pHandle = GetCurrentProcess();
            SetProcessWorkingSetSize(pHandle, -1, -1);
           // MainWindow._3dEffectWindow = null;
        }

        [DllImport("KERNEL32.DLL", EntryPoint = "SetProcessWorkingSetSize", SetLastError = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern bool SetProcessWorkingSetSize(IntPtr pProcess, int dwMinimumWorkingSetSize, int dwMaximumWorkingSetSize);

        [DllImport("KERNEL32.DLL", EntryPoint = "GetCurrentProcess", SetLastError = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern IntPtr GetCurrentProcess();

    }
}
