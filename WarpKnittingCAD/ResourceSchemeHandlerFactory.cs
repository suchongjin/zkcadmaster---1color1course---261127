//浏览器读取嵌入资源 构造

using CefSharp;
namespace WarpKnittingCAD
{
    class ResourceSchemeHandlerFactory : ISchemeHandlerFactory
    {
        public IResourceHandler Create(IBrowser browser, IFrame frame, string schemeName, IRequest request)
        {
            return new ResourceSchemeHandler();
        }

        public static string SchemeName
        {
            get
            {
                return "address"; //路径导航
            }
        }
    }
}