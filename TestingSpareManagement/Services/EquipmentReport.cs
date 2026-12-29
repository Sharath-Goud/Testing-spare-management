using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TestingSpareManagement.Models;

namespace TestingSpareManagement.Services
{
    public static class EquipmentReport
    {
        private const string Navy = "#1E2A78";
        private const string Purple = "#6D28D9";
        private const string Red = "#DC2626";
        private const string Amber = "#B45309";
        private const string Blue = "#2563EB";
        private const string Muted = "#64748B";
        private const string Border = "#E2E8F0";

        private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

        private static string Inr(decimal v) => "₹" + v.ToString("N2", India);
        private static string Rmb(decimal v) => "¥" + v.ToString("N2", CultureInfo.InvariantCulture);
        private static string Dash(string? v) => string.IsNullOrWhiteSpace(v) ? "-" : Clean(v.Trim());

        // Changes full-width Chinese punctuation, e.g. "（UR4）" to "(UR4)"
        private static string Clean(string v) => new string(v.Select(ch =>
            ch >= '\uFF01' && ch <= '\uFF5E' ? (char)(ch - 0xFEE0) :
            ch == '\u3000' ? ' ' : ch).ToArray());
        private static bool IsLow(EquipmentItem x) => x.Status == "LOW STOCK";
        private static string Scope(string? search) =>
            string.IsNullOrWhiteSpace(search) ? "All items" : $"Search: {search.Trim()}";

        // ============================== PDF ==============================
        public static byte[] Pdf(List<EquipmentItem> data, string? search, byte[]? logo)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            // Use Windows fonts for Chinese characters, and never crash on a missing symbol
            QuestPDF.Settings.UseSystemFonts = true;
            QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

            int totalQty = data.Sum(x => x.AvailableQuantity);
            decimal totalInr = data.Sum(x => x.UnitPriceINR * x.AvailableQuantity);
            decimal totalRmb = data.Sum(x => x.UnitPriceRMB * x.AvailableQuantity);
            int lowCount = data.Count(IsLow);

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(18);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(7.5f).FontFamily("Lato", "Microsoft YaHei", "Segoe UI Symbol").FontColor("#0F172A"));

                    page.Header().PaddingBottom(8).Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.ConstantItem(140).Height(40).AlignMiddle().Element(e =>
                            {
                                if (logo != null) e.Image(logo).FitArea();
                                else e.Text("FOXLINK").FontSize(18).Bold().FontColor(Navy);
                            });
                            row.RelativeItem().AlignMiddle().Column(c =>
                            {
                                c.Item().AlignCenter().Text("EQUIPMENT CONSUMABLES REPORT")
                                    .FontSize(15).Bold().FontColor(Navy);
                                c.Item().AlignCenter().Text("Testing Spare Management System")
                                    .FontSize(9).FontColor(Muted);
                            });
                            row.ConstantItem(140).AlignMiddle().Column(c =>
                            {
                                c.Item().AlignRight().Text($"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}").FontColor(Muted);
                                c.Item().AlignRight().Text(Scope(search)).FontColor(Muted);
                            });
                        });
                        col.Item().PaddingTop(6).LineHorizontal(2).LineColor(Navy);
                    });

                    page.Content().Column(col =>
                    {
                        col.Item().PaddingBottom(10).Row(row =>
                        {
                            row.Spacing(8);
                            void Card(string label, string value, string color) =>
                                row.RelativeItem().Border(1).BorderColor(Border).BorderLeft(4).BorderColor(color)
                                    .PaddingVertical(6).PaddingHorizontal(10).Column(c =>
                                    {
                                        c.Item().Text(label).FontSize(7).Bold().FontColor(Muted);
                                        c.Item().Text(value).FontSize(14).Bold().FontColor(color);
                                    });

                            Card("TOTAL ITEMS", data.Count.ToString("N0", India), Purple);
                            Card("AVAILABLE QTY (SETS)", totalQty.ToString("N0", India), Blue);
                            Card("STOCK VALUE (INR)", Inr(totalInr), Navy);
                            Card("STOCK VALUE (RMB)", Rmb(totalRmb), Amber);
                            Card("LOW STOCK ITEMS", lowCount.ToString("N0", India), Red);
                        });

                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(24);    // S.No
                                c.RelativeColumn(2.2f);  // Spare item
                                c.RelativeColumn(1.4f);  // Part number
                                c.RelativeColumn(1);     // Brand
                                c.ConstantColumn(48);    // Project
                                c.ConstantColumn(44);    // Station
                                c.ConstantColumn(46);    // Location
                                c.ConstantColumn(34);    // Qty
                                c.ConstantColumn(34);    // Alert min
                                c.ConstantColumn(54);    // Unit INR
                                c.ConstantColumn(48);    // Unit RMB
                                c.ConstantColumn(64);    // Stock value
                                c.ConstantColumn(52);    // Status
                            });

                            // 0 = left, 1 = centre, 2 = right
                            int[] align = { 1, 0, 0, 0, 1, 1, 1, 2, 2, 2, 2, 2, 1 };
                            IContainer Place(IContainer c, int i) =>
                                align[i] == 2 ? c.AlignRight() : align[i] == 1 ? c.AlignCenter() : c.AlignLeft();

                            table.Header(header =>
                            {
                                string[] titles = { "S.NO", "SPARE ITEM", "PART NUMBER", "BRAND", "PROJECT", "STATION",
                                    "LOCATION", "QTY", "MIN", "UNIT (₹)", "UNIT (¥)", "VALUE (₹)", "STATUS" };
                                for (int i = 0; i < titles.Length; i++)
                                    Place(header.Cell().Background(Navy).PaddingVertical(6).PaddingHorizontal(3).AlignMiddle(), i)
                                        .Text(titles[i]).FontSize(7).Bold().FontColor(Colors.White);
                            });

                            int number = 0;
                            foreach (var item in data)
                            {
                                number++;
                                var bg = number % 2 == 0 ? "#F5F7FB" : "#FFFFFF";

                                IContainer Cell(int i) => Place(table.Cell().Background(bg)
                                    .BorderBottom(0.5f).BorderColor(Border)
                                    .ShowEntire()
                                    .PaddingVertical(5).PaddingHorizontal(3).AlignMiddle(), i);

                                Cell(0).Text(number.ToString());
                                Cell(1).Text(Dash(item.TestItemName)).Bold();
                                Cell(2).Text(Dash(item.PartNumber));
                                Cell(3).Text(Dash(item.BrandManufacturer));
                                Cell(4).Text(Dash(item.ProjectCode));
                                Cell(5).Text(Dash(item.AssignedEquipment));
                                Cell(6).Text(Dash(item.StorageLocation));
                                Cell(7).Text(item.AvailableQuantity.ToString("N0", India)).Bold();
                                Cell(8).Text(item.AlertThreshold.ToString("N0", India));
                                Cell(9).Text(Inr(item.UnitPriceINR));
                                Cell(10).Text(Rmb(item.UnitPriceRMB));
                                Cell(11).Text(Inr(item.UnitPriceINR * item.AvailableQuantity)).Bold();
                                Cell(12).Text(IsLow(item) ? "LOW STOCK" : "SAFE").Bold()
                                    .FontColor(IsLow(item) ? Red : "#15803D");
                            }

                            IContainer Total(IContainer c) => c.Background("#E0E7FF").PaddingVertical(7).PaddingHorizontal(3);

                            Total(table.Cell().ColumnSpan(7)).AlignRight().Text("GRAND TOTAL").Bold().FontColor(Navy);
                            Total(table.Cell()).AlignRight().Text(totalQty.ToString("N0", India)).Bold().FontColor(Navy);
                            Total(table.Cell().ColumnSpan(3)).Text("");
                            Total(table.Cell()).AlignRight().Text(Inr(totalInr)).Bold().FontColor(Navy);
                            Total(table.Cell()).Text("");
                        });
                    });
                    page.Footer().PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().Text("Foxlink Testing Spare Management System").FontSize(7).FontColor(Muted);
                        row.ConstantItem(120).AlignRight().Text(text =>
                        {
                            text.DefaultTextStyle(x => x.FontSize(7).FontColor(Muted));
                            text.Span("Page ");
                            text.CurrentPageNumber();
                            text.Span(" of ");
                            text.TotalPages();
                        });
                    });
                });
            }).GeneratePdf();
        }

        // ============================== EXCEL ==============================
        public static byte[] Excel(List<EquipmentItem> data, string? search, string? logoPath)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Equipment Consumables");
            ws.ShowGridLines = false;
            ws.Style.Font.FontName = "Calibri";
            ws.Style.Font.FontSize = 10;
            ws.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            double[] widths = { 7, 32, 24, 16, 12, 12, 13, 9, 9, 14, 13, 16, 14 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
            const int last = 13;

            // Logo and titles
            ws.Row(1).Height = 26;
            ws.Row(2).Height = 20;
            if (logoPath != null)
            {
                var logo = ws.AddPicture(logoPath).MoveTo(ws.Cell("A1"), 4, 4);
                double scale = Math.Min(140.0 / logo.OriginalWidth, 52.0 / logo.OriginalHeight);
                logo.WithSize((int)(logo.OriginalWidth * scale), (int)(logo.OriginalHeight * scale));
            }

            void Title(int row, string value, double size, string color)
            {
                var range = ws.Range(row, 3, row, 10).Merge();
                range.FirstCell().Value = value;
                range.Style.Font.FontSize = size;
                range.Style.Font.Bold = true;
                range.Style.Font.FontColor = XLColor.FromHtml(color);
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }

            Title(1, "EQUIPMENT CONSUMABLES REPORT", 16, Navy);
            Title(2, "Testing Spare Management System", 11, Muted);

            void Info(int row, string value)
            {
                var range = ws.Range(row, 11, row, last).Merge();
                range.FirstCell().Value = value;
                range.Style.Font.FontColor = XLColor.FromHtml(Muted);
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            }

            Info(1, $"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}");
            Info(2, Scope(search));
            ws.Range(3, 1, 3, last).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            ws.Range(3, 1, 3, last).Style.Border.BottomBorderColor = XLColor.FromHtml(Navy);

            // Summary cards
            void Card(int from, int to, string label, decimal value, string format, string color)
            {
                var head = ws.Range(5, from, 5, to).Merge();
                head.FirstCell().Value = label;
                head.Style.Font.Bold = true;
                head.Style.Font.FontColor = XLColor.White;
                head.Style.Fill.BackgroundColor = XLColor.FromHtml(color);

                var body = ws.Range(6, from, 6, to).Merge();
                body.FirstCell().Value = value;
                body.Style.NumberFormat.Format = format;
                body.Style.Font.Bold = true;
                body.Style.Font.FontSize = 15;
                body.Style.Font.FontColor = XLColor.FromHtml(color);

                var box = ws.Range(5, from, 6, to);
                box.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                box.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                box.Style.Border.OutsideBorderColor = XLColor.FromHtml(color);
            }

            ws.Row(6).Height = 24;
            Card(1, 2, "TOTAL ITEMS", data.Count, "#,##0", Purple);
            Card(3, 4, "AVAILABLE QTY (SETS)", data.Sum(x => x.AvailableQuantity), "#,##0", Blue);
            Card(5, 7, "STOCK VALUE (INR)", data.Sum(x => x.UnitPriceINR * x.AvailableQuantity), "₹#,##0.00", Navy);
            Card(8, 10, "STOCK VALUE (RMB)", data.Sum(x => x.UnitPriceRMB * x.AvailableQuantity), "¥#,##0.00", Amber);
            Card(11, 13, "LOW STOCK ITEMS", data.Count(IsLow), "#,##0", Red);

            // Table
            const int headerRow = 8;
            string[] headers = { "S.NO", "SPARE ITEM", "PART NUMBER", "BRAND", "PROJECT", "STATION", "LOCATION",
                "QTY", "ALERT MIN", "UNIT PRICE (INR)", "UNIT PRICE (RMB)", "STOCK VALUE (INR)", "STATUS" };
            for (int i = 0; i < headers.Length; i++) ws.Cell(headerRow, i + 1).Value = headers[i];

            var head8 = ws.Range(headerRow, 1, headerRow, last);
            head8.Style.Font.Bold = true;
            head8.Style.Font.FontColor = XLColor.White;
            head8.Style.Fill.BackgroundColor = XLColor.FromHtml(Navy);
            head8.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Row(headerRow).Height = 22;

            int r = headerRow;
            foreach (var item in data)
            {
                r++;
                ws.Cell(r, 1).Value = r - headerRow;
                ws.Cell(r, 2).Value = Dash(item.TestItemName);
                ws.Cell(r, 3).Value = Dash(item.PartNumber);
                ws.Cell(r, 4).Value = Dash(item.BrandManufacturer);
                ws.Cell(r, 5).Value = Dash(item.ProjectCode);
                ws.Cell(r, 6).Value = Dash(item.AssignedEquipment);
                ws.Cell(r, 7).Value = Dash(item.StorageLocation);
                ws.Cell(r, 8).Value = item.AvailableQuantity;
                ws.Cell(r, 9).Value = item.AlertThreshold;
                ws.Cell(r, 10).Value = item.UnitPriceINR;
                ws.Cell(r, 11).Value = item.UnitPriceRMB;
                ws.Cell(r, 12).FormulaA1 = $"H{r}*J{r}";
                ws.Cell(r, 13).Value = IsLow(item) ? "LOW STOCK" : "SAFE";
                ws.Cell(r, 13).Style.Font.Bold = true;
                ws.Cell(r, 13).Style.Font.FontColor = XLColor.FromHtml(IsLow(item) ? Red : "#15803D");
                if (r % 2 == 0) ws.Range(r, 1, r, last).Style.Fill.BackgroundColor = XLColor.FromHtml("#F5F7FB");
            }

            int lastData = Math.Max(r, headerRow + 1);
            int totalRow = lastData + 1;

            foreach (int c in new[] { 1, 5, 6, 7, 8, 9, 13 })
                ws.Range(headerRow + 1, c, lastData, c).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(headerRow + 1, 2, lastData, 4).Style.Alignment.WrapText = true;

            // SUBTOTAL follows the filter the reader applies
            ws.Range(totalRow, 1, totalRow, 7).Merge().FirstCell().Value = "GRAND TOTAL";
            ws.Cell(totalRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            foreach (var (col, letter) in new[] { (8, "H"), (12, "L") })
                ws.Cell(totalRow, col).FormulaA1 = $"SUBTOTAL(9,{letter}{headerRow + 1}:{letter}{lastData})";

            var total = ws.Range(totalRow, 1, totalRow, last);
            total.Style.Font.Bold = true;
            total.Style.Fill.BackgroundColor = XLColor.FromHtml("#E0E7FF");
            ws.Row(totalRow).Height = 20;

            ws.Range(headerRow + 1, 8, totalRow, 9).Style.NumberFormat.Format = "#,##0";
            ws.Range(headerRow + 1, 10, totalRow, 10).Style.NumberFormat.Format = "₹#,##0.00";
            ws.Range(headerRow + 1, 11, totalRow, 11).Style.NumberFormat.Format = "¥#,##0.00";
            ws.Range(headerRow + 1, 12, totalRow, 12).Style.NumberFormat.Format = "₹#,##0.00";

            var grid = ws.Range(headerRow, 1, totalRow, last);
            grid.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            grid.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            grid.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
            grid.Style.Border.InsideBorderColor = XLColor.FromHtml("#CBD5E1");

            ws.Range(headerRow, 1, lastData, last).SetAutoFilter();
            ws.SheetView.FreezeRows(headerRow);

            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);
            ws.PageSetup.Margins.Left = 0.25;
            ws.PageSetup.Margins.Right = 0.25;
            ws.PageSetup.Footer.Right.AddText("Page ");
            ws.PageSetup.Footer.Right.AddText(XLHFPredefinedText.PageNumber);

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }
    }
}