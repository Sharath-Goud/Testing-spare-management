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
    public static class ConsumptionReport
    {
        private const string Navy = "#1E2A78";
        private const string Purple = "#6D28D9";
        private const string Red = "#DC2626";
        private const string Amber = "#B45309";
        private const string Blue = "#2563EB";
        private const string Muted = "#64748B";
        private const string Border = "#E2E8F0";

        private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

        private static string Inr(decimal? v) => v.HasValue ? "₹" + v.Value.ToString("N2", India) : "-";
        private static string Rmb(decimal? v) => v.HasValue ? "¥" + v.Value.ToString("N2", CultureInfo.InvariantCulture) : "-";
        private static string Dash(string? v) => string.IsNullOrWhiteSpace(v) ? "-" : v.Trim();

        private static string Shift(string? v) =>
            v != null && v.StartsWith("Shift-A") ? "A (Day)" :
            v != null && v.StartsWith("Shift-B") ? "B (Night)" : Dash(v);

        // "2063242 - M.GOPI BHARATH" -> ("M.GOPI BHARATH", "2063242")
        private static (string Name, string Id) Dri(string? value)
        {
            var parts = Dash(value).Split(" - ", 2);
            return parts.Length == 2 ? (parts[1], parts[0]) : (parts[0], "");
        }

        private static string Period(List<DailyConsumptionItem> data, string? filterDate)
        {
            if (!string.IsNullOrEmpty(filterDate)) return $"Date: {filterDate}";
            if (data.Count == 0) return "No records";
            return $"{data.Min(x => x.ConsumptionDate):dd-MM-yyyy} to {data.Max(x => x.ConsumptionDate):dd-MM-yyyy}";
        }

        // ============================== PDF ==============================
        public static byte[] Pdf(List<DailyConsumptionItem> data, string? filterDate, byte[]? logo)
        {
            QuestPDF.Settings.License = LicenseType.Community;

            int totalQty = data.Sum(x => x.QuantityUsed);
            decimal totalInr = data.Sum(x => x.TotalCostINR ?? 0);
            decimal totalCny = data.Sum(x => x.TotalCostCNY ?? 0);

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(18);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(7.5f).FontFamily("Lato").FontColor("#0F172A"));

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
                                c.Item().AlignCenter().Text("DAILY CONSUMPTION REPORT")
                                    .FontSize(15).Bold().FontColor(Navy);
                                c.Item().AlignCenter().Text("Testing Spare Management System")
                                    .FontSize(9).FontColor(Muted);
                            });
                            row.ConstantItem(140).AlignMiddle().Column(c =>
                            {
                                c.Item().AlignRight().Text($"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}").FontColor(Muted);
                                c.Item().AlignRight().Text(Period(data, filterDate)).FontColor(Muted);
                            });
                        });
                        col.Item().PaddingTop(6).LineHorizontal(2).LineColor(Navy);
                    });

                    page.Content().Column(col =>
                    {
                        // Summary cards (first page)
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

                            Card("TOTAL RECORDS", data.Count.ToString("N0", India), Purple);
                            Card("TOTAL QUANTITY (PCS)", totalQty.ToString("N0", India), Blue);
                            Card("TOTAL EXPENSE (INR)", Inr(totalInr), Red);
                            Card("TOTAL EXPENSE (RMB)", Rmb(totalCny), Amber);
                        });

                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(24);    // S.No
                                c.ConstantColumn(48);    // Date
                                c.RelativeColumn(2.2f);  // Spare item
                                c.RelativeColumn(1);     // Brand
                                c.RelativeColumn(1.3f);  // Part number
                                c.ConstantColumn(40);    // Shift
                                c.ConstantColumn(48);    // Project
                                c.ConstantColumn(40);    // Station
                                c.ConstantColumn(26);    // Qty
                                c.ConstantColumn(34);    // Line
                                c.RelativeColumn(1.7f);  // DRI
                                c.ConstantColumn(52);    // Unit price
                                c.ConstantColumn(62);    // Total INR
                                c.ConstantColumn(52);    // Total RMB
                            });

                            // 0 = left, 1 = centre, 2 = right
                            int[] align = { 1, 1, 0, 0, 0, 1, 1, 1, 2, 1, 0, 2, 2, 2 };
                            IContainer Place(IContainer c, int i) =>
                                align[i] == 2 ? c.AlignRight() : align[i] == 1 ? c.AlignCenter() : c.AlignLeft();

                            table.Header(header =>
                            {
                                string[] titles = { "S.NO", "DATE", "SPARE ITEM", "BRAND", "PART NUMBER", "SHIFT",
                                    "PROJECT", "STATION", "QTY", "LINE", "DRI ENGINEER", "UNIT (₹)", "TOTAL (₹)", "TOTAL (¥)" };
                                for (int i = 0; i < titles.Length; i++)
                                    Place(header.Cell().Background(Navy).PaddingVertical(6).PaddingHorizontal(3).AlignMiddle(), i)
                                        .Text(titles[i]).FontSize(7).Bold().FontColor(Colors.White);
                            });

                            int number = 0;
                            foreach (var item in data)
                            {
                                number++;
                                var bg = number % 2 == 0 ? "#F5F7FB" : "#FFFFFF";
                                var dri = Dri(item.DriEngineer);

                                IContainer Cell(int i) => Place(table.Cell().Background(bg)
                                    .BorderBottom(0.5f).BorderColor(Border)
                                    .ShowEntire()   // keeps a row from splitting across pages
                                    .PaddingVertical(4).PaddingHorizontal(3).AlignMiddle(), i);

                                Cell(0).Text(number.ToString());
                                Cell(1).Text(item.ConsumptionDate.ToString("dd-MM-yyyy"));
                                Cell(2).Text(Dash(item.SpareDetails)).Bold();
                                Cell(3).Text(Dash(item.Brand));
                                Cell(4).Text(Dash(item.PartNumber));
                                Cell(5).Text(Shift(item.WorkingShift));
                                Cell(6).Text(Dash(item.ProjectCode));
                                Cell(7).Text(Dash(item.EquipmentStation));
                                Cell(8).Text(item.QuantityUsed.ToString()).Bold();
                                Cell(9).Text(Dash(item.LineTarget));
                                Cell(10).Column(c =>
                                {
                                    c.Item().Text(dri.Name);
                                    if (dri.Id != "") c.Item().Text(dri.Id).FontSize(6.5f).FontColor(Muted);
                                });
                                Cell(11).Text(Inr(item.UnitCostINR));
                                Cell(12).Text(Inr(item.TotalCostINR)).Bold();
                                Cell(13).Text(Rmb(item.TotalCostCNY));
                            }

                            IContainer Total(IContainer c) => c.Background("#E0E7FF").PaddingVertical(7).PaddingHorizontal(3);

                            Total(table.Cell().ColumnSpan(8)).AlignRight().Text("GRAND TOTAL").Bold().FontColor(Navy);
                            Total(table.Cell()).AlignRight().Text(totalQty.ToString("N0", India)).Bold().FontColor(Navy);
                            Total(table.Cell().ColumnSpan(3)).Text("");
                            Total(table.Cell()).AlignRight().Text(Inr(totalInr)).Bold().FontColor(Navy);
                            Total(table.Cell()).AlignRight().Text(Rmb(totalCny)).Bold().FontColor(Navy);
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
        public static byte[] Excel(List<DailyConsumptionItem> data, string? filterDate, string? logoPath)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Daily Consumption");
            ws.ShowGridLines = false;
            ws.Style.Font.FontName = "Calibri";
            ws.Style.Font.FontSize = 10;
            ws.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            double[] widths = { 7, 12, 30, 14, 20, 11, 12, 10, 8, 9, 28, 13, 16, 14 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
            const int last = 14;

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
                var range = ws.Range(row, 3, row, 11).Merge();
                range.FirstCell().Value = value;
                range.Style.Font.FontSize = size;
                range.Style.Font.Bold = true;
                range.Style.Font.FontColor = XLColor.FromHtml(color);
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }

            Title(1, "DAILY CONSUMPTION REPORT", 16, Navy);
            Title(2, "Testing Spare Management System", 11, Muted);

            void Info(int row, string value)
            {
                var range = ws.Range(row, 12, row, last).Merge();
                range.FirstCell().Value = value;
                range.Style.Font.FontColor = XLColor.FromHtml(Muted);
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            }

            Info(1, $"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}");
            Info(2, Period(data, filterDate));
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
            Card(1, 3, "TOTAL RECORDS", data.Count, "#,##0", Purple);
            Card(5, 7, "TOTAL QUANTITY (PCS)", data.Sum(x => x.QuantityUsed), "#,##0", Blue);
            Card(9, 11, "TOTAL EXPENSE (INR)", data.Sum(x => x.TotalCostINR ?? 0), "₹#,##0.00", Red);
            Card(12, 14, "TOTAL EXPENSE (RMB)", data.Sum(x => x.TotalCostCNY ?? 0), "¥#,##0.00", Amber);

            // Table
            const int headerRow = 8;
            string[] headers = { "S.NO", "DATE", "SPARE ITEM", "BRAND", "PART NUMBER", "SHIFT", "PROJECT",
                "STATION", "QTY", "LINE", "DRI ENGINEER", "UNIT PRICE (INR)", "TOTAL (INR)", "TOTAL (RMB)" };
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
                ws.Cell(r, 2).Value = item.ConsumptionDate.Date;
                ws.Cell(r, 3).Value = Dash(item.SpareDetails);
                ws.Cell(r, 4).Value = Dash(item.Brand);
                ws.Cell(r, 5).Value = Dash(item.PartNumber);
                ws.Cell(r, 6).Value = Shift(item.WorkingShift);
                ws.Cell(r, 7).Value = Dash(item.ProjectCode);
                ws.Cell(r, 8).Value = Dash(item.EquipmentStation);
                ws.Cell(r, 9).Value = item.QuantityUsed;
                ws.Cell(r, 10).Value = Dash(item.LineTarget);
                ws.Cell(r, 11).Value = Dash(item.DriEngineer);
                if (item.UnitCostINR.HasValue) ws.Cell(r, 12).Value = item.UnitCostINR.Value;
                if (item.TotalCostINR.HasValue) ws.Cell(r, 13).Value = item.TotalCostINR.Value;
                if (item.TotalCostCNY.HasValue) ws.Cell(r, 14).Value = item.TotalCostCNY.Value;
                if (r % 2 == 0) ws.Range(r, 1, r, last).Style.Fill.BackgroundColor = XLColor.FromHtml("#F5F7FB");
            }

            int lastData = Math.Max(r, headerRow + 1);
            int totalRow = lastData + 1;

            foreach (int c in new[] { 1, 2, 6, 7, 8, 9, 10 })
                ws.Range(headerRow + 1, c, lastData, c).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(headerRow + 1, 3, lastData, 5).Style.Alignment.WrapText = true;
            ws.Range(headerRow + 1, 11, lastData, 11).Style.Alignment.WrapText = true;
            ws.Range(headerRow + 1, 2, lastData, 2).Style.DateFormat.Format = "dd-MM-yyyy";

            // SUBTOTAL follows the filter the reader applies
            ws.Range(totalRow, 1, totalRow, 8).Merge().FirstCell().Value = "GRAND TOTAL";
            ws.Cell(totalRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            foreach (var (col, letter) in new[] { (9, "I"), (13, "M"), (14, "N") })
                ws.Cell(totalRow, col).FormulaA1 = $"SUBTOTAL(9,{letter}{headerRow + 1}:{letter}{lastData})";

            var total = ws.Range(totalRow, 1, totalRow, last);
            total.Style.Font.Bold = true;
            total.Style.Fill.BackgroundColor = XLColor.FromHtml("#E0E7FF");
            ws.Row(totalRow).Height = 20;

            ws.Range(headerRow + 1, 9, totalRow, 9).Style.NumberFormat.Format = "#,##0";
            ws.Range(headerRow + 1, 12, totalRow, 13).Style.NumberFormat.Format = "₹#,##0.00";
            ws.Range(headerRow + 1, 14, totalRow, 14).Style.NumberFormat.Format = "¥#,##0.00";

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