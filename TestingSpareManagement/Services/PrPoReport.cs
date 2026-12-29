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
    public static class PrPoReport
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

        // China purchases are in RMB, everything else in INR (same rule as the screen)
        private static bool IsRmb(PrPoItem x) => string.Equals(x.PurchaseOriginRegion?.Trim(),
            "China Purchase_CN", StringComparison.OrdinalIgnoreCase);
        private static string Money(PrPoItem x, decimal v) => IsRmb(x) ? Rmb(v) : Inr(v);

        // Check whether the item has been delivered to the floor
        private static bool IsDeliveredToFloor(PrPoItem x)
        {
            return string.Equals(
                x.ShipmentStatus?.Trim(),
                "Delivered to Floor",
                StringComparison.OrdinalIgnoreCase);
        }

        // ============================== PDF ==============================
        public static byte[] Pdf(List<PrPoItem> data, int year, string scope, byte[]? logo)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            QuestPDF.Settings.UseSystemFonts = true;
            QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

            int totalQty = data.Sum(x => x.Quantity);
            decimal totalInr = data.Where(x => !IsRmb(x)).Sum(x => x.TotalCost);
            decimal totalRmb = data.Where(IsRmb).Sum(x => x.TotalCost);
            int delivered = data.Count(IsDeliveredToFloor);

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(18);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(7).FontFamily("Lato", "Microsoft YaHei", "Segoe UI Symbol").FontColor("#0F172A"));

                    page.Header().PaddingBottom(8).Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.ConstantItem(170).Height(40).AlignMiddle().Element(e =>
                            {
                                if (logo != null) e.Image(logo).FitArea();
                                else e.Text("FOXLINK").FontSize(18).Bold().FontColor(Navy);
                            });
                            row.RelativeItem().AlignMiddle().Column(c =>
                            {
                                c.Item().AlignCenter().Text($"PR & PO TRACKER REPORT - {year}")
                                    .FontSize(15).Bold().FontColor(Navy);
                                c.Item().AlignCenter().Text("Procurement Requisition & Purchase Tracking Ledger")
                                    .FontSize(9).FontColor(Muted);
                            });
                            row.ConstantItem(170).AlignMiddle().Column(c =>
                            {
                                c.Item().AlignRight().Text($"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}").FontColor(Muted);
                                c.Item().AlignRight().Text(Clean(scope)).FontColor(Muted);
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

                            Card("TOTAL RECORDS", data.Count.ToString("N0", India), Purple);
                            Card("TOTAL QUANTITY", totalQty.ToString("N0", India), Blue);
                            Card("TOTAL COST (INR)", Inr(totalInr), Red);
                            Card("TOTAL COST (RMB)", Rmb(totalRmb), Amber);
                            Card("DELIVERED", delivered.ToString("N0", India), "#15803D");
                        });

                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(22);    // S.No
                                c.ConstantColumn(46);    // Date
                                c.RelativeColumn(2);     // Spare item
                                c.ConstantColumn(54);    // PR number
                                c.ConstantColumn(46);    // PO status
                                c.ConstantColumn(44);    // Project
                                c.RelativeColumn(1.2f);  // Origin
                                c.RelativeColumn(1);     // Buyer
                                c.RelativeColumn(1.4f);  // Vendor
                                c.ConstantColumn(24);    // Qty
                                c.ConstantColumn(52);    // Unit price
                                c.ConstantColumn(26);    // Tax
                                c.ConstantColumn(60);    // Total
                                c.RelativeColumn(1.3f);  // Shipment
                                c.ConstantColumn(46);    // Delivery
                                c.RelativeColumn(1.3f);  // Remarks
                            });

                            // 0 = left, 1 = centre, 2 = right
                            int[] align = { 1, 1, 0, 0, 1, 1, 0, 0, 0, 2, 2, 2, 2, 0, 1, 0 };
                            IContainer Place(IContainer c, int i) =>
                                align[i] == 2 ? c.AlignRight() : align[i] == 1 ? c.AlignCenter() : c.AlignLeft();

                            table.Header(header =>
                            {
                                string[] titles = { "S.NO", "DATE", "SPARE ITEM", "PR NO", "PO STATUS", "PROJECT",
                                    "ORIGIN", "BUYER", "VENDOR", "QTY", "UNIT PRICE", "TAX", "TOTAL COST",
                                    "SHIPMENT", "DELIVERY", "REMARKS" };
                                for (int i = 0; i < titles.Length; i++)
                                    Place(header.Cell().Background(Navy).PaddingVertical(6).PaddingHorizontal(3).AlignMiddle(), i)
                                        .Text(titles[i]).FontSize(6.5f).Bold().FontColor(Colors.White);
                            });

                            if (data.Count == 0)
                                table.Cell().ColumnSpan(16).Padding(12).AlignCenter()
                                    .Text("No records found.").FontColor(Muted);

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
                                Cell(1).Text(item.RequisitionDate.ToString("dd-MM-yyyy"));
                                Cell(2).Text(Dash(item.AssetTarget)).Bold();
                                Cell(3).Text(Dash(item.PrNumber));
                                Cell(4).Text(Dash(item.PoStatus));
                                Cell(5).Text(Dash(item.ProjectCode));
                                Cell(6).Text(Dash(item.PurchaseOriginRegion));
                                Cell(7).Text(Dash(item.BuyerName));
                                Cell(8).Text(Dash(item.VendorName));
                                Cell(9).Text(item.Quantity.ToString("N0", India)).Bold();
                                Cell(10).Text(Money(item, item.UnitPrice));
                                Cell(11).Text($"{item.TaxPercent:0.##}%");
                                Cell(12).Text(Money(item, item.TotalCost)).Bold();
                                Cell(13).Column(c =>
                                {
                                    c.Item().Text(Dash(item.ShipmentStatus));
                                    if (!string.IsNullOrWhiteSpace(item.ShipmentTrackingNo))
                                        c.Item().Text(Dash(item.ShipmentTrackingNo)).FontSize(6).FontColor(Muted);
                                });
                                Cell(14).Text(item.DeliveryDate?.ToString("dd-MM-yyyy") ?? "-");
                                Cell(15).Text(Dash(item.Remarks));
                            }

                            IContainer Total(IContainer c) => c.Background("#E0E7FF").PaddingVertical(7).PaddingHorizontal(3);

                            Total(table.Cell().ColumnSpan(9)).AlignRight().Text("GRAND TOTAL").Bold().FontColor(Navy);
                            Total(table.Cell()).AlignRight().Text(totalQty.ToString("N0", India)).Bold().FontColor(Navy);
                            Total(table.Cell().ColumnSpan(2)).Text("");
                            Total(table.Cell()).AlignRight().Column(c =>
                            {
                                c.Item().AlignRight().Text(Inr(totalInr)).Bold().FontColor(Navy);
                                c.Item().AlignRight().Text(Rmb(totalRmb)).Bold().FontColor(Amber);
                            });
                            Total(table.Cell().ColumnSpan(3)).Text("");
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
        public static byte[] Excel(List<PrPoItem> data, int year, string scope, string? logoPath)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("PR PO Tracker");
            ws.ShowGridLines = false;
            ws.Style.Font.FontName = "Calibri";
            ws.Style.Font.FontSize = 10;
            ws.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            double[] widths = { 7, 12, 32, 16, 13, 12, 20, 16, 22, 8, 8, 14, 14, 9, 13, 16, 20, 16, 14, 28 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
            const int last = 20;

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
                var range = ws.Range(row, 4, row, 16).Merge();
                range.FirstCell().Value = value;
                range.Style.Font.FontSize = size;
                range.Style.Font.Bold = true;
                range.Style.Font.FontColor = XLColor.FromHtml(color);
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }

            Title(1, $"PR & PO TRACKER REPORT - {year}", 16, Navy);
            Title(2, "Procurement Requisition & Purchase Tracking Ledger", 11, Muted);

            void Info(int row, string value)
            {
                var range = ws.Range(row, 17, row, last).Merge();
                range.FirstCell().Value = value;
                range.Style.Font.FontColor = XLColor.FromHtml(Muted);
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            }

            Info(1, $"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}");
            Info(2, scope);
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
            Card(5, 7, "TOTAL QUANTITY", data.Sum(x => x.Quantity), "#,##0", Blue);
            Card(9, 12, "TOTAL COST (INR)", data.Where(x => !IsRmb(x)).Sum(x => x.TotalCost), "₹#,##0.00", Red);
            Card(14, 16, "TOTAL COST (RMB)", data.Where(IsRmb).Sum(x => x.TotalCost), "¥#,##0.00", Amber);
            Card(18, 20, "DELIVERED", data.Count(IsDeliveredToFloor), "#,##0", "#15803D");

            // Table
            const int headerRow = 8;
            string[] headers = { "S.NO", "DATE", "SPARE ITEM", "PR NUMBER", "PO STATUS", "PROJECT", "ORIGIN",
                "BUYER", "VENDOR", "QTY", "CUR", "UNIT PRICE", "SUBTOTAL", "TAX %", "TAX AMOUNT",
                "TOTAL COST", "SHIPMENT STATUS", "SHIPMENT NO", "DELIVERY DATE", "REMARKS" };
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
                ws.Cell(r, 2).Value = item.RequisitionDate.Date;
                ws.Cell(r, 3).Value = Dash(item.AssetTarget);
                ws.Cell(r, 4).Value = Dash(item.PrNumber);
                ws.Cell(r, 5).Value = Dash(item.PoStatus);
                ws.Cell(r, 6).Value = Dash(item.ProjectCode);
                ws.Cell(r, 7).Value = Dash(item.PurchaseOriginRegion);
                ws.Cell(r, 8).Value = Dash(item.BuyerName);
                ws.Cell(r, 9).Value = Dash(item.VendorName);
                ws.Cell(r, 10).Value = item.Quantity;
                ws.Cell(r, 11).Value = IsRmb(item) ? "RMB" : "INR";
                ws.Cell(r, 12).Value = item.UnitPrice;
                ws.Cell(r, 13).Value = item.Subtotal;
                ws.Cell(r, 14).Value = item.TaxPercent / 100m;
                ws.Cell(r, 15).Value = item.TaxAmount;
                ws.Cell(r, 16).Value = item.TotalCost;
                ws.Cell(r, 17).Value = Dash(item.ShipmentStatus);
                ws.Cell(r, 18).Value = Dash(item.ShipmentTrackingNo);
                if (item.DeliveryDate.HasValue) ws.Cell(r, 19).Value = item.DeliveryDate.Value.Date;
                else ws.Cell(r, 19).Value = "-";
                ws.Cell(r, 20).Value = Dash(item.Remarks);

                string money = IsRmb(item) ? "¥#,##0.00" : "₹#,##0.00";
                foreach (int c in new[] { 12, 13, 15, 16 })
                    ws.Cell(r, c).Style.NumberFormat.Format = money;
                if (r % 2 == 0) ws.Range(r, 1, r, last).Style.Fill.BackgroundColor = XLColor.FromHtml("#F5F7FB");
            }

            int lastData = Math.Max(r, headerRow + 1);
            int totalRow = lastData + 2;   // two rows: INR and RMB

            foreach (int c in new[] { 1, 2, 5, 6, 10, 11, 14, 19 })
                ws.Range(headerRow + 1, c, lastData, c).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            foreach (int c in new[] { 3, 7, 8, 9, 17, 20 })
                ws.Range(headerRow + 1, c, lastData, c).Style.Alignment.WrapText = true;
            ws.Range(headerRow + 1, 2, lastData, 2).Style.DateFormat.Format = "dd-MM-yyyy";
            ws.Range(headerRow + 1, 19, lastData, 19).Style.DateFormat.Format = "dd-MM-yyyy";
            ws.Range(headerRow + 1, 14, lastData, 14).Style.NumberFormat.Format = "0.##%";

            foreach (var (row, cur, format) in new[] { (lastData + 1, "INR", "₹#,##0.00"), (totalRow, "RMB", "¥#,##0.00") })
            {
                ws.Range(row, 1, row, 9).Merge().FirstCell().Value = $"GRAND TOTAL ({cur})";
                ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                string match = $"$K${headerRow + 1}:$K${lastData},\"{cur}\"";
                ws.Cell(row, 10).FormulaA1 = $"SUMIF({match},J{headerRow + 1}:J{lastData})";
                foreach (var (col, letter) in new[] { (13, "M"), (15, "O"), (16, "P") })
                {
                    ws.Cell(row, col).FormulaA1 = $"SUMIF({match},{letter}{headerRow + 1}:{letter}{lastData})";
                    ws.Cell(row, col).Style.NumberFormat.Format = format;
                }
                var total = ws.Range(row, 1, row, last);
                total.Style.Font.Bold = true;
                total.Style.Fill.BackgroundColor = XLColor.FromHtml("#E0E7FF");
                ws.Row(row).Height = 20;
            }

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