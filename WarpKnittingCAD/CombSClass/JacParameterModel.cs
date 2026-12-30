using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace WarpKnittingCAD.CombSClass
{
    public class JacParameterModel
    {
        // 标签名称
        public string Jac1Name { get; set; }
        public bool IsJac1LoopFChecked { get; set; }
        public bool IsJac1LoopBChecked { get; set; }
        public bool IsJac1LoopFEnabled { get; set; }
        public bool IsJac1LoopBEnabled { get; set; }
        public bool IsJac1VPointFChecked { get; set; }
        public bool IsJac1VPointBChecked { get; set; }
        public bool IsJac1VPointEnabled { get; set; }
        public string SelectedJac1RT { get; set; }
        // 下拉框选中值 (-1,-2,0,1,2)
        public bool SelectedJac1RTEnabled { get; set; }
        // 子贾卡工位勾选（三把贾卡 × 线圈/V点 × X.1/X.2/X.3 共 18 项）
        // Jac1：线圈 3 项 + V点 3 项
        public bool IsJac11LChecked { get; set; } = true;
        public bool IsJac12LChecked { get; set; } = true;
        public bool IsJac13LChecked { get; set; } = true;
        public bool IsJac11VChecked { get; set; }
        public bool IsJac12VChecked { get; set; }
        public bool IsJac13VChecked { get; set; }
        // Jac1 子工位表头文本（如 "3.1", "3.2", "3.3"）
        public string Jac11Header { get; set; }
        public string Jac12Header { get; set; }
        public string Jac13Header { get; set; }
        // Jac1 第3子工位是否存在（三工位机型为 true，两工位为 false）
        public bool IsJac13Station { get; set; }
        // 标签名称
        public string Jac2Name { get; set; }
        public bool IsJac2LoopFChecked { get; set; }
        public bool IsJac2LoopBChecked { get; set; }
        public bool IsJac2LoopFEnabled { get; set; }
        public bool IsJac2LoopBEnabled { get; set; }
        public bool IsJac2VPointFChecked { get; set; }
        public bool IsJac2VPointBChecked { get; set; }
        public bool IsJac2VPointEnabled { get; set; }
        // 下拉框选中值 (-1,-2,0,1,2)
        public string SelectedJac2RT { get; set; }
        // 下拉框选中值 (-1,-2,0,1,2)
        public bool SelectedJac2RTEnabled { get; set; }
        // Jac2：线圈 3 项 + V点 3 项
        public bool IsJac21LChecked { get; set; }
        public bool IsJac22LChecked { get; set; }
        public bool IsJac23LChecked { get; set; }
        public bool IsJac21VChecked { get; set; }
        public bool IsJac22VChecked { get; set; }
        public bool IsJac23VChecked { get; set; }
        // Jac2 子工位表头文本
        public string Jac21Header { get; set; }
        public string Jac22Header { get; set; }
        public string Jac23Header { get; set; }
        public bool IsJac23Station { get; set; }
        // 标签名称
        public string Jac3Name { get; set; }
        public bool IsJac3LoopFChecked { get; set; }
        public bool IsJac3LoopFEnabled { get; set; }
        public bool IsJac3LoopBEnabled { get; set; }
        public bool IsJac3LoopBChecked { get; set; }
        public bool IsJac3VPointFChecked { get; set; }
        public bool IsJac3VPointBChecked { get; set; }
        public bool IsJac3VPointEnabled { get; set; }
        // 下拉框选中值 (-1,-2,0,1,2)
        public string SelectedJac3RT { get; set; }
        // 下拉框选中值 (-1,-2,0,1,2)
        public bool SelectedJac3RTEnabled { get; set; }
        // Jac3：线圈 3 项 + V点 3 项
        public bool IsJac31LChecked { get; set; }
        public bool IsJac32LChecked { get; set; }
        public bool IsJac33LChecked { get; set; }
        public bool IsJac31VChecked { get; set; }
        public bool IsJac32VChecked { get; set; }
        public bool IsJac33VChecked { get; set; }
        // Jac3 子工位表头文本
        public string Jac31Header { get; set; }
        public string Jac32Header { get; set; }
        public string Jac33Header { get; set; }
        public bool IsJac33Station { get; set; }
    }
}
