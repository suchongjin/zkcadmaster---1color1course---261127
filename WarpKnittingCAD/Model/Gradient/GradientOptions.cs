using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WarpKnittingCAD.Model.Gradient
{
    public class GradientOptions
    {
        public int Density1 { get; set; }
        public int Density2 { get; set; }
        public string GradientType { get; set; }
        public string GradientDirection { get; set; }
        public string GradientScope { get; set; }
        public bool IsGlobalGradient { get; set; }
        public double Parameter { get; set; }
        public double PhaseShift { get; set; }

    }
}
