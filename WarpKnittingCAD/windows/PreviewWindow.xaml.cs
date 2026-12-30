using iText.IO.Image;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Win32;
using System;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WarpKnittingCAD.windows
{
    /// <summary>
    /// PreviewWindow.xaml 的交互逻辑
    /// </summary>
    public partial class PreviewWindow : Window
    {
        private ProcessData _template;
        private FlowDocument _currentDocument;
        private BitmapSource _qrCodeImage;
        public PreviewWindow(MainWindow mainWindow, ProcessDataWindow processData)
        {
            InitializeComponent();
            _template = new ProcessData(processData);
            this.Owner = mainWindow;

            try
            {
                _currentDocument = _template.CreateProcessDataDocument(mainWindow);
                documentReader.Document = _currentDocument;

                // 强制使用 A4 纸张大小 (8.27 x 11.69 英寸)
                _currentDocument.PageWidth = 8.27 * 96.0;
                _currentDocument.PageHeight = 11.69 * 96.0;
                // 使用 0.5 英寸作为页边距
                _currentDocument.PagePadding = new Thickness(0.5 * 96.0);
                // 限制列宽为页面宽度减去左右内边距，避免多栏布局导致换页异常
                _currentDocument.ColumnWidth = _currentDocument.PageWidth - _currentDocument.PagePadding.Left - _currentDocument.PagePadding.Right;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"生成模板失败: {ex.Message}", (String)Application.Current.FindResource("ExError"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            #region 页眉生成二维码 待优化
            //try
            //{
            //    // 生成二维码内容并位图（使用小尺寸用于文档显示）
            //    string qrContent = _template.GenerateQRCodeContent();
            //    _qrCodeImage = _template.GenerateQRCodeBitmap(qrContent, 240);

            //    _currentDocument = _template.CreateProcessDataDocument();

            //    // 在文档中添加二维码（右上角）
            //    AddQRCodeToDocument(_currentDocument);

            //    documentReader.Document = _currentDocument;

            //    // 强制使用 A4 纸张大小 (8.27 x 11.69 英寸)
            //    _currentDocument.PageWidth = 8.27 * 96.0;
            //    _currentDocument.PageHeight = 11.69 * 96.0;
            //    _currentDocument.PagePadding = new Thickness(0.5 * 96.0);
            //    _currentDocument.ColumnWidth = _currentDocument.PageWidth -
            //        _currentDocument.PagePadding.Left - _currentDocument.PagePadding.Right;
            //}
            //catch (Exception ex)
            //{
            //    MessageBox.Show($"生成模板失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            //}
            #endregion
        }

        private void AddQRCodeToDocument(FlowDocument currentDocument)
        {
            if (_qrCodeImage == null) return;
            // 创建二维码图片元素
            System.Windows.Controls.Image qrImage = new System.Windows.Controls.Image
            {
                Source = _qrCodeImage,
                Width = 120,
                Height = 120,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0)
            };

            // 创建标题放在中间
            StackPanel titlePanel = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            TextBlock titleCn = new TextBlock
            {
                Text = "杰嘉科技工艺数据模板",
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center
            };
            TextBlock titleEn = new TextBlock
            {
                Text = "Zayka Technology Process Data Template",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center
            };
            titlePanel.Children.Add(titleCn);
            titlePanel.Children.Add(titleEn);

            // 使用 Grid 将标题放中间，二维码放右侧
            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });

            // 占位左侧（用于让中间真正居中）
            // 中间放标题（让标题跨越前两列并居中）
            Grid.SetColumn(titlePanel, 0);
            Grid.SetColumnSpan(titlePanel, 2);
            headerGrid.Children.Add(titlePanel);

            // 右侧放二维码
            Grid.SetColumn(qrImage, 2);
            headerGrid.Children.Add(qrImage);

            BlockUIContainer headerContainer = new BlockUIContainer(headerGrid) { Margin = new Thickness(0, 0, 0, 8) };

            // 将 header 插入到文档开头
            if (currentDocument.Blocks.FirstBlock != null)
                currentDocument.Blocks.InsertBefore(currentDocument.Blocks.FirstBlock, headerContainer);
            else
                currentDocument.Blocks.Add(headerContainer);
        }

        private void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentDocument == null)
            {
                MessageBox.Show("请先生成工艺数据模板", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                PrintDialog printDialog = new PrintDialog();
                // 设置打印选项
                printDialog.PrintTicket = new PrintTicket
                {
                    PageOrientation = PageOrientation.Portrait,
                    OutputColor = OutputColor.Monochrome
                };
                // 显示打印对话框
                if (printDialog.ShowDialog() == true)
                {
                    // 打印 FlowDocument 的 DocumentPaginator
                    IDocumentPaginatorSource idp = _currentDocument as IDocumentPaginatorSource;
                    if (idp != null)
                    {
                        printDialog.PrintDocument(idp.DocumentPaginator, "杰嘉科技工艺数据模板");
                    }
                    else
                    {
                        // 备用：转换为 FixedDocument 并打印
                        FixedDocument fixedDoc = ConvertToFixedDocument(_currentDocument);
                        printDialog.PrintDocument(fixedDoc.DocumentPaginator, "杰嘉科技工艺数据模板");
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打印失败: {ex.Message}", (String)Application.Current.FindResource("ExError"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportPdfButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentDocument == null)
            {
                MessageBox.Show("请先生成工艺数据模板", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                SaveFileDialog saveDialog = new SaveFileDialog
                {
                    Filter = "PDF 文件 (*.pdf)|*.pdf",
                    Title = "保存工艺数据模板",
                    FileName = "工艺数据模板.pdf"
                };

                if (saveDialog.ShowDialog() == true)
                {
                    ConvertToPdf(_currentDocument, saveDialog.FileName);
                    MessageBox.Show("PDF 导出成功。", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show((String)Application.Current.FindResource("ImportFailure") + ex.Message, 
                    (String)Application.Current.FindResource("ExError"), 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private FixedDocument ConvertToFixedDocument(FlowDocument flowDoc)
        {
            // 简单实现：将 FlowDocument 的分页器渲染到 FixedDocument
            FixedDocument fixedDoc = new FixedDocument();

            IDocumentPaginatorSource idp = flowDoc as IDocumentPaginatorSource;
            if (idp != null)
            {
                DocumentPaginator paginator = idp.DocumentPaginator;
                paginator.ComputePageCount();
                for (int i = 0; i < paginator.PageCount; i++)
                {
                    DocumentPage page = paginator.GetPage(i);
                    FixedPage fixedPage = new FixedPage();
                    fixedPage.Width = page.Size.Width;
                    fixedPage.Height = page.Size.Height;
                    // 将视觉内容添加到 FixedPage
                    // 将页面视觉渲染为 VisualBrush，并用 Rectangle 承载，便于添加到 FixedPage
                    Visual visual = page.Visual as Visual;
                    if (visual != null)
                    {
                        VisualBrush vb = new VisualBrush(visual);
                        System.Windows.Shapes.Rectangle rect = new System.Windows.Shapes.Rectangle
                        {
                            Width = fixedPage.Width,
                            Height = fixedPage.Height,
                            Fill = vb
                        };
                        fixedPage.Children.Add(rect);
                    }
                    PageContent pageContent = new PageContent();
                    ((IAddChild)pageContent).AddChild(fixedPage);
                    fixedDoc.Pages.Add(pageContent);
                }
            }

            return fixedDoc;
        }

        // 导出功能暂未实现以避免额外依赖
        private void ConvertToPdf(FlowDocument flowDoc, string filename)
        {
            IDocumentPaginatorSource idp = flowDoc as IDocumentPaginatorSource;
            if (idp == null) 
                throw new ArgumentException("FlowDocument 必须实现 IDocumentPaginatorSource");

            DocumentPaginator paginator = idp.DocumentPaginator;
            // Ensure paginator has a valid page size. If not, fall back to A4 (in device-independent pixels at 96 DPI).
            if (paginator.PageSize.Width <= 0 || paginator.PageSize.Height <= 0)
            {
                paginator.PageSize = new Size(8.27 * 96.0, 11.69 * 96.0); // A4
            }
            paginator.ComputePageCount();

            // 使用较高 DPI 保证清晰度
            const double dpi = 150.0;

            using (var writer = new PdfWriter(filename))
            using (var pdf = new PdfDocument(writer))
            using (var doc = new iText.Layout.Document(pdf))
            {
                doc.SetMargins(0, 0, 0, 0);

                for (int i = 0; i < paginator.PageCount; i++)
                {
                    DocumentPage page = paginator.GetPage(i);
                    var size = page.Size;
                    if (size.Width <= 0 || size.Height <= 0)
                    {
                        size = paginator.PageSize;
                    }

                    int pixelWidth = (int)Math.Ceiling(size.Width * dpi / 96.0);
                    int pixelHeight = (int)Math.Ceiling(size.Height * dpi / 96.0);

                    RenderTargetBitmap rtb = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
                    // Render the page visual into a DrawingVisual to ensure it is a UIElement-like visual
                    Visual pageVisual = page.Visual as Visual;
                    DrawingVisual dv = new DrawingVisual();
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        dc.DrawRectangle(new VisualBrush(pageVisual), null, new Rect(new System.Windows.Point(), size));
                    }
                    rtb.Render(dv);

                    PngBitmapEncoder encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(rtb));
                    byte[] imgBytes;
                    using (var ms = new MemoryStream())
                    {
                        encoder.Save(ms);
                        imgBytes = ms.ToArray();
                    }

                    if (imgBytes == null || imgBytes.Length == 0)
                        throw new InvalidOperationException($"Rendered image for page {i} is empty.");

                    float pageWidthPt = (float)(size.Width * 72.0 / 96.0);
                    float pageHeightPt = (float)(size.Height * 72.0 / 96.0);

                    // add new page with specific size
                    pdf.AddNewPage(new PageSize(pageWidthPt, pageHeightPt));

                    var imageData = ImageDataFactory.Create(imgBytes);
                    var image = new iText.Layout.Element.Image(imageData);
                    image.ScaleToFit(pageWidthPt, pageHeightPt);
                    image.SetFixedPosition(pdf.GetNumberOfPages(), 0, 0);
                    doc.Add(image);
                }

                doc.Close();
            }
        }
    }
}
