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
    public static class BudgetReport
    {
        private const string Navy = "#1E2A78";
        private const string Purple = "#6D28D9";
        private const string Red = "#DC2626";
        private const string Green = "#15803D";
        private const string Blue = "#2563EB";
        private const string Muted = "#64748B";
        private const string Border = "#E2E8F0";

        private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

        private static string Inr(decimal v) => (v < 0 ? "-" : "") + "₹" + Math.Abs(v).ToString("N0", India);
        private static string Rmb(decimal v) => "¥" + v.ToString("N2", CultureInfo.InvariantCulture);

        private sealed class Totals
        {
            public decimal Budget, Expense, Saved;
            public int OverMonths;
            public decimal Remaining => Budget - Expense;
            public decimal Used => Budget > 0 ? Expense / Budget : 0;

            public Totals(List<MonthlyLedgerItem> data)
            {
                Budget = data.Sum(x => x.AllocatedBudgetINR);
                Expense = data.Sum(x => x.ActualExpensesINR);
                Saved = data.Sum(x => Math.Max(0, x.AllocatedBudgetINR - x.ActualExpensesINR));
                OverMonths = data.Count(x => x.ActualExpensesINR > x.AllocatedBudgetINR);
            }
        }

        // ============================== PDF ==============================
        public static byte[] Pdf(List<MonthlyLedgerItem> ledger, int year, decimal rmbRate, byte[]? logo)
        {
            QuestPDF.Settings.License = LicenseType.Community;

            var data = ledger.OrderBy(x => x.MonthNumber).ToList();
            var t = new Totals(data);
            var highest = data.OrderByDescending(x => x.ActualExpensesINR).FirstOrDefault();

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Lato").FontColor("#0F172A"));

                    // ----- Header with logo (repeats on every page) -----
                    page.Header().PaddingBottom(8).Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            row.ConstantItem(130).Height(40).AlignMiddle().Element(e =>
                            {
                                if (logo != null) e.Image(logo).FitArea();
                                else e.Text("FOXLINK").FontSize(18).Bold().FontColor(Navy);
                            });
                            row.RelativeItem().AlignMiddle().AlignCenter().Column(c =>
                            {
                                c.Item().AlignCenter().Text("BUDGET & EXPENDITURE REPORT")
                                    .FontSize(15).Bold().FontColor(Navy);
                                c.Item().AlignCenter().Text($"Testing Spare Management System  |  Year {year}")
                                    .FontSize(9).FontColor(Muted);
                            });
                            row.ConstantItem(130).AlignMiddle().Column(c =>
                            {
                                c.Item().AlignRight().Text($"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}")
                                    .FontSize(8).FontColor(Muted);
                                c.Item().AlignRight().Text($"Months reported: {data.Count}")
                                    .FontSize(8).FontColor(Muted);
                            });
                        });
                        col.Item().PaddingTop(6).LineHorizontal(2).LineColor(Navy);
                    });

                    page.Content().Column(col =>
                    {
                        col.Spacing(8);

                        // ----- Summary cards -----
                        col.Item().Row(row =>
                        {
                            row.Spacing(8);
                            void Card(string label, string value, string note, string color) =>
                                row.RelativeItem().Border(1).BorderColor(Border).BorderLeft(4).BorderColor(color)
                                    .PaddingVertical(5).PaddingHorizontal(10).Column(c =>
                                    {
                                        c.Item().Text(label).FontSize(7).Bold().FontColor(Muted);
                                        c.Item().Text(value).FontSize(15).Bold().FontColor(color);
                                        c.Item().Text(note).FontSize(7).FontColor(Muted);
                                    });

                            Card("TOTAL ALLOCATED", Inr(t.Budget), Rmb(t.Budget * rmbRate), Purple);
                            Card("TOTAL EXPENSES", Inr(t.Expense), Rmb(t.Expense * rmbRate), Red);
                            Card("TOTAL SAVED", Inr(t.Saved), Rmb(t.Saved * rmbRate), Blue);
                            Card("BUDGET USED", t.Used.ToString("P1", CultureInfo.InvariantCulture),
                                t.OverMonths == 0 ? "All months within budget" : $"{t.OverMonths} month(s) over budget",
                                t.OverMonths == 0 ? Green : Red);
                        });

                        // ----- Line chart -----
                        col.Item().Text("Monthly Trend: Budget vs Actual Expense (₹ Lakhs)")
                            .FontSize(10).Bold().FontColor(Navy);
                        col.Item().Svg(BudgetCharts.Line(data));

                        // ----- Pie chart and highlights -----
                        col.Item().Row(row =>
                        {
                            row.Spacing(12);
                            row.ConstantItem(440).Column(c =>
                            {
                                c.Item().Text("Month-wise Share of Expenses").FontSize(10).Bold().FontColor(Navy);
                                c.Item().PaddingTop(4).Svg(BudgetCharts.Pie(data));
                            });
                            row.RelativeItem().Border(1).BorderColor(Border).Padding(10).Column(c =>
                            {
                                c.Spacing(7);
                                c.Item().Text("Key Highlights").FontSize(10).Bold().FontColor(Navy);
                                void Fact(string label, string value) => c.Item().Row(r =>
                                {
                                    r.RelativeItem().Text(label).FontColor(Muted);
                                    r.ConstantItem(125).AlignRight().Text(value).Bold();
                                });

                                Fact("Highest spend", highest == null ? "-" : $"{highest.MonthName} ({Inr(highest.ActualExpensesINR)})");
                                Fact("Average per month", Inr(data.Count == 0 ? 0 : t.Expense / data.Count));
                                Fact("Net balance", Inr(t.Remaining));
                                Fact("Months over budget", t.OverMonths.ToString());
                            });
                        });

                        // ----- Ledger table on its own page -----
                        col.Item().PageBreak();
                        col.Item().Text("Month-wise Budget Ledger").FontSize(11).Bold().FontColor(Navy);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.4f);
                                for (int i = 0; i < 5; i++) c.RelativeColumn(1.2f);
                                c.RelativeColumn(0.8f);
                            });

                            table.Header(header =>
                            {
                                string[] titles = { "MONTH", "ALLOCATED (₹)", "EXPENSES (₹)", "EXPENSES (¥)",
                                                    "REMAINING (₹)", "SAVED (₹)", "STATUS" };
                                for (int i = 0; i < titles.Length; i++)
                                {
                                    var cell = header.Cell().Background(Navy).PaddingVertical(7).PaddingHorizontal(6);
                                    var aligned = i == 0 ? cell.AlignLeft() : i == 6 ? cell.AlignCenter() : cell.AlignRight();
                                    aligned.Text(titles[i]).FontSize(8).Bold().FontColor(Colors.White);
                                }
                            });

                            IContainer Body(string bg) => table.Cell().Background(bg)
                                .BorderBottom(1).BorderColor(Border).PaddingVertical(6).PaddingHorizontal(6);

                            for (int i = 0; i < data.Count; i++)
                            {
                                var m = data[i];
                                var balance = m.AllocatedBudgetINR - m.ActualExpensesINR;
                                var bg = i % 2 == 0 ? "#FFFFFF" : "#F8FAFC";

                                Body(bg).Text($"{m.MonthName} {year}").Bold();
                                Body(bg).AlignRight().Text(Inr(m.AllocatedBudgetINR));
                                Body(bg).AlignRight().Text(Inr(m.ActualExpensesINR));
                                Body(bg).AlignRight().Text(Rmb(m.ActualExpensesINR * rmbRate));
                                Body(bg).AlignRight().Text(Inr(balance)).FontColor(balance < 0 ? Red : "#0F172A");
                                Body(bg).AlignRight().Text(Inr(Math.Max(0, balance))).FontColor(Green);
                                Body(balance < 0 ? "#FEE2E2" : "#DCFCE7").AlignCenter()
                                    .Text(balance < 0 ? "DANGER" : "SAFE").Bold()
                                    .FontColor(balance < 0 ? "#991B1B" : Green);
                            }

                            string[] total = { "TOTAL", Inr(t.Budget), Inr(t.Expense), Rmb(t.Expense * rmbRate),
                                               Inr(t.Remaining), Inr(t.Saved), "" };
                            for (int i = 0; i < total.Length; i++)
                            {
                                var cell = table.Cell().Background("#E0E7FF").PaddingVertical(7).PaddingHorizontal(6);
                                (i == 0 ? cell.AlignLeft() : cell.AlignRight()).Text(total[i]).Bold().FontColor(Navy);
                            }
                        });
                    });

                    page.Footer().Row(row =>
                    {
                        row.RelativeItem().Text("Foxlink Testing Spare Management System")
                            .FontSize(7).FontColor(Muted);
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
        // ClosedXML cannot create native Excel charts, so the charts are inserted as pictures.
        private static byte[] ChartImage(string svg, float width, float height)
        {
            QuestPDF.Settings.License = LicenseType.Community;

            return Document.Create(c => c.Page(page =>
            {
                page.Size(new PageSize(width, height));
                page.PageColor(Colors.White);
                page.Content().Svg(svg);
            }))
                .GenerateImages(new ImageGenerationSettings { RasterDpi = 216 })
                .First();
        }

        public static byte[] Excel(List<MonthlyLedgerItem> ledger, int year, decimal rmbRate, string? logoPath)
        {
            var data = ledger.OrderBy(x => x.MonthNumber).ToList();
            var t = new Totals(data);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add($"Budget {year}");
            ws.ShowGridLines = false;
            ws.Style.Font.FontName = "Calibri";
            ws.Columns(1, 7).Width = 20;

            // Logo and titles
            ws.Row(1).Height = 26;
            ws.Row(2).Height = 20;
            if (logoPath != null)
            {
                var logo = ws.AddPicture(logoPath).MoveTo(ws.Cell("A1"), 4, 4);
                double scale = Math.Min(135.0 / logo.OriginalWidth, 52.0 / logo.OriginalHeight);
                logo.WithSize((int)(logo.OriginalWidth * scale), (int)(logo.OriginalHeight * scale));
            }

            void Title(int row, string value, double size, string color)
            {
                var range = ws.Range(row, 2, row, 6).Merge();
                range.FirstCell().Value = value;
                range.Style.Font.FontSize = size;
                range.Style.Font.Bold = true;
                range.Style.Font.FontColor = XLColor.FromHtml(color);
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }

            Title(1, "BUDGET & EXPENDITURE REPORT", 16, Navy);
            Title(2, $"Testing Spare Management System  |  Year {year}", 11, Muted);
            ws.Cell(1, 7).Value = $"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}";
            ws.Cell(1, 7).Style.Font.FontSize = 9;
            ws.Cell(1, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            ws.Range(3, 1, 3, 7).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            ws.Range(3, 1, 3, 7).Style.Border.BottomBorderColor = XLColor.FromHtml(Navy);

            // Summary cards
            void Card(int col, string label, XLCellValue value, string format, string color)
            {
                var head = ws.Cell(5, col);
                head.Value = label;
                head.Style.Font.Bold = true;
                head.Style.Font.FontColor = XLColor.White;
                head.Style.Fill.BackgroundColor = XLColor.FromHtml(color);

                var body = ws.Cell(6, col);
                body.Value = value;
                body.Style.NumberFormat.Format = format;
                body.Style.Font.Bold = true;
                body.Style.Font.FontSize = 15;
                body.Style.Font.FontColor = XLColor.FromHtml(color);

                var box = ws.Range(5, col, 6, col);
                box.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                box.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                box.Style.Border.OutsideBorderColor = XLColor.FromHtml(color);
            }

            ws.Row(6).Height = 24;
            Card(1, "TOTAL ALLOCATED", t.Budget, "₹#,##0", Purple);
            Card(3, "TOTAL EXPENSES", t.Expense, "₹#,##0", Red);
            Card(5, "TOTAL SAVED", t.Saved, "₹#,##0", Blue);
            Card(7, "BUDGET USED", t.Used, "0.0%", t.OverMonths == 0 ? Green : Red);

            // Charts
            void Section(int row, string value)
            {
                ws.Cell(row, 1).Value = value;
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 1).Style.Font.FontSize = 12;
                ws.Cell(row, 1).Style.Font.FontColor = XLColor.FromHtml(Navy);
            }

            Section(8, "Monthly Trend: Budget vs Actual Expense (₹ Lakhs)");
            using (var line = new MemoryStream(ChartImage(BudgetCharts.Line(data), 800, 185)))
                ws.AddPicture(line).MoveTo(ws.Cell(9, 1)).WithSize(980, 227);

            Section(22, "Month-wise Share of Expenses");
            using (var pie = new MemoryStream(ChartImage(BudgetCharts.Pie(data), 480, 170)))
                ws.AddPicture(pie).MoveTo(ws.Cell(23, 1), 120, 0).WithSize(734, 260);

            // Ledger table
            const int headerRow = 39;
            Section(headerRow - 1, "Month-wise Budget Ledger");
            string[] headers = { "MONTH", "ALLOCATED (INR)", "EXPENSES (INR)", "EXPENSES (RMB)",
                                 "REMAINING (INR)", "SAVED (INR)", "STATUS" };
            for (int i = 0; i < headers.Length; i++)
            {
                var cell = ws.Cell(headerRow, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(Navy);
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }

            int r = headerRow + 1;
            foreach (var m in data)
            {
                var balance = m.AllocatedBudgetINR - m.ActualExpensesINR;
                ws.Cell(r, 1).Value = $"{m.MonthName} {year}";
                ws.Cell(r, 2).Value = m.AllocatedBudgetINR;
                ws.Cell(r, 3).Value = m.ActualExpensesINR;
                ws.Cell(r, 4).Value = m.ActualExpensesINR * rmbRate;
                ws.Cell(r, 5).Value = balance;
                ws.Cell(r, 6).Value = Math.Max(0, balance);

                var status = ws.Cell(r, 7);
                status.Value = balance < 0 ? "DANGER" : "SAFE";
                status.Style.Font.Bold = true;
                status.Style.Font.FontColor = XLColor.FromHtml(balance < 0 ? "#991B1B" : Green);
                status.Style.Fill.BackgroundColor = XLColor.FromHtml(balance < 0 ? "#FEE2E2" : "#DCFCE7");
                status.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                r++;
            }

            ws.Cell(r, 1).Value = "TOTAL";
            ws.Cell(r, 2).Value = t.Budget;
            ws.Cell(r, 3).Value = t.Expense;
            ws.Cell(r, 4).Value = t.Expense * rmbRate;
            ws.Cell(r, 5).Value = t.Remaining;
            ws.Cell(r, 6).Value = t.Saved;
            ws.Range(r, 1, r, 7).Style.Font.Bold = true;
            ws.Range(r, 1, r, 7).Style.Fill.BackgroundColor = XLColor.FromHtml("#E0E7FF");

            ws.Range(headerRow + 1, 2, r, 6).Style.NumberFormat.Format = "₹#,##0.00";
            ws.Range(headerRow + 1, 4, r, 4).Style.NumberFormat.Format = "¥#,##0.00";

            var table = ws.Range(headerRow, 1, r, 7);
            table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
            table.Style.Border.InsideBorderColor = XLColor.FromHtml("#CBD5E1");

            // Printing: landscape, one page wide, table on page 2
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.Margins.Left = 0.3;
            ws.PageSetup.Margins.Right = 0.3;
            ws.PageSetup.AddHorizontalPageBreak(headerRow - 2);

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }
    }
}