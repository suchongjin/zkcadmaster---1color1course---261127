//浏览器读取嵌入资源方法
using CefSharp;
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
namespace WarpKnittingCAD
{
    public class ResourceSchemeHandler : ResourceHandler
    {
        public override CefReturnValue ProcessRequestAsync(IRequest request, ICallback callback)
        {
            var names = this.GetType().Assembly.GetManifestResourceNames();
            Uri u = new Uri(request.Url);
            String file = u.Authority + u.AbsolutePath; // 注：目录名需全为小写字母，否则将无法得到 Resource

            /*Console.WriteLine("命名空间名:" + System.Reflection.MethodBase.GetCurrentMethod().DeclaringType.Namespace + " " + this.GetType().Namespace);
            Console.WriteLine("程序集名:" + ass.GetName().Name);//如果程序集与默认命名空间不同,从程序集名中读取命名空间中资源将读不到*/
            Assembly ass = Assembly.GetExecutingAssembly();
            String resourcePath = this.GetType().Namespace + "." + file.Replace("/", "."); // 你可以设置断点看看这里的值

            Task.Run(() =>
            {
                using (callback)
                {
                    if (ass.GetManifestResourceInfo(resourcePath) != null)
                    {
                        Stream stream = ass.GetManifestResourceStream(resourcePath);
                        string mimeType = "application/octet-stream";
                        switch (Path.GetExtension(file))
                        {
                            case ".html":
                                mimeType = "text/html";
                                break;
                            case ".js":
                                mimeType = "text/javascript";
                                break;
                            case ".css":
                                mimeType = "text/css";
                                break;
                            case ".png":
                                mimeType = "image/png";
                                break;
                            case ".appcache":
                                break;
                            case ".manifest":
                                mimeType = "text/cache-manifest";
                                break;
                            case ".json":
                                mimeType = "text/json";
                                break;
                        }

                        // Reset the stream position to 0 so the stream can be copied into the underlying unmanaged buffer
                        stream.Position = 0;
                        // Populate the response values - No longer need to implement GetResponseHeaders (unless you need to perform a redirect)
                        ResponseLength = stream.Length;
                        MimeType = mimeType;
                        StatusCode = (int)HttpStatusCode.OK;
                        Stream = stream;

                        callback.Continue();
                    }
                    else
                    {
                        callback.Cancel();
                    }
                }
            });

            return CefReturnValue.Continue;
        }
    }
}