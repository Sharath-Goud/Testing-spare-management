using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TestingSpareManagement.Models;
using TestingSpareManagement.ViewModels;
using CommandType = System.Data.CommandType;
using ParameterDirection = System.Data.ParameterDirection;
using QuestPDF.Fluent;
using SqlDbType = System.Data.SqlDbType;

namespace TestingSpareManagement.Controllers
{
    public class MasterConnectorController : Controller
    {
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;

        public MasterConnectorController(
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            _configuration = configuration;
            _environment = environment;
        }


        [HttpGet]
        public async Task<IActionResult> Index(
            int pageNumber = 1,
            int pageSize = 15)
        {
            const int recordsPerPage = 15;

            if (pageNumber < 1)
                pageNumber = 1;

            // Always display exactly 15 records per page.
            pageSize = recordsPerPage;

            var model = new MasterConnectorViewModel
            {
                CurrentPage = pageNumber,
                PageSize = pageSize
            };

            var result = await GetMasterConnectors(pageNumber, pageSize);

            model.Connectors = result.Connectors;
            model.TotalRecords = result.TotalRecords;

            if (model.TotalRecords > 0 && pageNumber > model.TotalPages)
            {
                return RedirectToAction(nameof(Index), new
                {
                    pageNumber = model.TotalPages
                });
            }

            await LoadProjects(model);
            await LoadTestingStations();

            return View(model);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(MasterConnectorViewModel model)
        {
            ValidateConnector(model);

            if (!ModelState.IsValid)
            {
                await LoadConnectorReport(model);
                return View("Index", model);
            }

            string? photoPath = null;

            if (model.PhotoFile != null && model.PhotoFile.Length > 0)
            {
                photoPath = await SavePhotoAsync(model.PhotoFile);

                if (!ModelState.IsValid)
                {
                    await LoadConnectorReport(model);
                    return View("Index", model);
                }
            }

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.InsertMasterConnector", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@StationProfile", SqlDbType.NVarChar, 100).Value =
                model.Connector.StationProfile.Trim();

            command.Parameters.Add("@ProjectCode", SqlDbType.NVarChar, 100).Value =
                string.IsNullOrWhiteSpace(model.Connector.ProjectCode)
                    ? DBNull.Value
                    : model.Connector.ProjectCode.Trim();


            command.Parameters.Add("@ConnectorCodeType", SqlDbType.NVarChar, 100).Value =
    string.IsNullOrWhiteSpace(model.Connector.ConnectorCodeType)
        ? string.Empty
        : model.Connector.ConnectorCodeType.Trim();

            command.Parameters.Add("@DescriptionPartNo", SqlDbType.NVarChar, 250).Value =
                model.Connector.DescriptionPartNo.Trim();

            command.Parameters.Add("@PhotoPath", SqlDbType.NVarChar, 500).Value =
                (object?)photoPath ?? DBNull.Value;

            command.Parameters.Add("@LifeCycleLimit", SqlDbType.NVarChar, 50).Value =
                (object?)model.Connector.LifeCycleLimit ?? DBNull.Value;

            command.Parameters.Add("@BaseStock", SqlDbType.Int).Value =
                model.Connector.BaseStock;

            command.Parameters.Add("@AlertThreshold", SqlDbType.Int).Value =
                model.Connector.AlertThreshold;

            var inr = command.Parameters.Add("@UnitCostINR", SqlDbType.Decimal);
            inr.Precision = 18;
            inr.Scale = 2;
            inr.Value = model.Connector.UnitCostINR;

            var cny = command.Parameters.Add("@UnitCostCNY", SqlDbType.Decimal);
            cny.Precision = 18;
            cny.Scale = 2;
            cny.Value = (object?)model.Connector.UnitCostCNY ?? DBNull.Value;

            command.Parameters.Add("@CreatedBy", SqlDbType.NVarChar, 100).Value =
                HttpContext.Session.GetString("EmployeeName") ?? "System";

            await connection.OpenAsync();
            await command.ExecuteNonQueryAsync();

            TempData["SuccessMessage"] = "Connector saved successfully.";
            return RedirectToAction(nameof(Index), new
            {
                pageNumber = Math.Max(1, model.CurrentPage)
            });
        }

        [HttpGet]
        public async Task<IActionResult> Edit(
            int id,
            int pageNumber = 1,
            int pageSize = 15)
        {
            if (id <= 0)
            {
                return BadRequest();
            }

            var connector = await GetMasterConnectorById(id);

            if (connector == null)
            {
                TempData["ErrorMessage"] = "Connector not found.";
                return RedirectToAction(nameof(Index));
            }

            var model = new MasterConnectorViewModel();

            model.Connector = connector;
            model.CurrentPage = pageNumber;
            model.PageSize = 15;

            await LoadConnectorReport(model);
            await LoadProjects(model);
            await LoadTestingStations();

            return View("Index", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(MasterConnectorViewModel model)
        {
            ValidateConnector(model);

            if (model.Connector.Id <= 0)
            {
                ModelState.AddModelError("", "Invalid connector ID.");
            }

            if (!ModelState.IsValid)
            {
                await LoadConnectorReport(model);
                await LoadProjects(model);
                await LoadTestingStations();

                return View("Index", model);
            }

            string? photoPath = null;

            if (model.PhotoFile != null && model.PhotoFile.Length > 0)
            {
                photoPath = await SavePhotoAsync(model.PhotoFile);

                if (!ModelState.IsValid)
                {
                    await LoadConnectorReport(model);
                    await LoadProjects(model);
                    await LoadTestingStations();

                    return View("Index", model);
                }
            }

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.UpdateMasterConnector", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@Id", SqlDbType.Int).Value = model.Connector.Id;

            command.Parameters.Add("@StationProfile", SqlDbType.NVarChar, 100).Value =
                model.Connector.StationProfile.Trim();


            command.Parameters.Add("@ProjectCode", SqlDbType.NVarChar, 100).Value =
                string.IsNullOrWhiteSpace(model.Connector.ProjectCode)
                    ? DBNull.Value
                    : model.Connector.ProjectCode.Trim();


            command.Parameters.Add("@ConnectorCodeType", SqlDbType.NVarChar, 100).Value =
    string.IsNullOrWhiteSpace(model.Connector.ConnectorCodeType)
        ? string.Empty
        : model.Connector.ConnectorCodeType.Trim();

            command.Parameters.Add("@DescriptionPartNo", SqlDbType.NVarChar, 250).Value =
                model.Connector.DescriptionPartNo.Trim();

            command.Parameters.Add("@PhotoPath", SqlDbType.NVarChar, 500).Value =
                (object?)photoPath ?? DBNull.Value;

            command.Parameters.Add("@LifeCycleLimit", SqlDbType.NVarChar, 50).Value =
                (object?)model.Connector.LifeCycleLimit ?? DBNull.Value;

            command.Parameters.Add("@BaseStock", SqlDbType.Int).Value =
                model.Connector.BaseStock;

            command.Parameters.Add("@AlertThreshold", SqlDbType.Int).Value =
                model.Connector.AlertThreshold;

            var inr = command.Parameters.Add("@UnitCostINR", SqlDbType.Decimal);
            inr.Precision = 18;
            inr.Scale = 2;
            inr.Value = model.Connector.UnitCostINR;

            var cny = command.Parameters.Add("@UnitCostCNY", SqlDbType.Decimal);
            cny.Precision = 18;
            cny.Scale = 2;
            cny.Value = (object?)model.Connector.UnitCostCNY ?? DBNull.Value;

            command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100).Value =
                HttpContext.Session.GetString("EmployeeName") ?? "System";

            await connection.OpenAsync();
            await command.ExecuteNonQueryAsync();

            TempData["SuccessMessage"] = "Connector updated successfully.";
            return RedirectToAction(nameof(Index), new
            {
                pageNumber = model.CurrentPage,
                pageSize = model.PageSize
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(
    int id,
    int pageNumber = 1)
        {
            if (id <= 0)
            {
                return BadRequest();
            }

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.DeleteMasterConnector", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;

            command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100).Value =
                HttpContext.Session.GetString("EmployeeName") ?? "System";

            await connection.OpenAsync();
            await command.ExecuteNonQueryAsync();

            TempData["SuccessMessage"] = "Connector deleted successfully.";
            return RedirectToAction(nameof(Index), new
            {
                pageNumber = Math.Max(1, pageNumber)
            });
        }

        [HttpGet]
public async Task<IActionResult> ExportExcel()
{
    try
    {
        var result = await GetMasterConnectors(1, 100000);
        var data = result.Connectors;

        using var workbook = new XLWorkbook();

        var ws = workbook.Worksheets.Add("Master Connector");

        const string navy = "#1E2A78";
        const string purple = "#6D28D9";
        const string blue = "#2563EB";
        const string red = "#DC2626";
        const string green = "#15803D";
        const string amber = "#B45309";
        const string muted = "#64748B";
        const string border = "#E2E8F0";

        ws.ShowGridLines = false;
        ws.Style.Font.FontName = "Calibri";
        ws.Style.Font.FontSize = 10;
        ws.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // COLUMN WIDTHS
        double[] widths =
        {
            8, 20, 15, 20, 32, 16, 16, 13, 18, 18, 16
        };

        for (int i = 0; i < widths.Length; i++)
            ws.Column(i + 1).Width = widths[i];

        // SUMMARY CALCULATIONS
        int totalStock = data.Sum(x => x.BaseStock);

        int lowStock = data.Count(x =>
            string.Equals(x.StockStatus?.Trim(), "LOW STOCK",
                StringComparison.OrdinalIgnoreCase));

        int safeStock = data.Count - lowStock;
        int activeConnectors = data.Count(x => x.IsActive);

        // LOGO
        string logoPath = Path.Combine(
            _environment.WebRootPath,
            "images",
            "Foxlink-logo.png");

        if (System.IO.File.Exists(logoPath))
        {
            var picture = ws.AddPicture(logoPath)
                .MoveTo(ws.Cell("A1"), 5, 5);

            double scale = Math.Min(
                125.0 / picture.OriginalWidth,
                48.0 / picture.OriginalHeight);

            picture.WithSize(
                (int)(picture.OriginalWidth * scale),
                (int)(picture.OriginalHeight * scale));
        }
        else
        {
            ws.Cell("A1").Value = "FOXLINK";
            ws.Cell("A1").Style.Font.Bold = true;
            ws.Cell("A1").Style.Font.FontSize = 17;
            ws.Cell("A1").Style.Font.FontColor =
                XLColor.FromHtml(navy);
        }

        // REPORT TITLE
        ws.Range("C1:H1").Merge();
        ws.Cell("C1").Value = "MASTER CONNECTOR INVENTORY REPORT";

        ws.Cell("C1").Style.Font.Bold = true;
        ws.Cell("C1").Style.Font.FontSize = 16;
        ws.Cell("C1").Style.Font.FontColor =
            XLColor.FromHtml(navy);

        ws.Cell("C1").Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Center;

        ws.Range("C2:H2").Merge();
        ws.Cell("C2").Value =
            "Connector Stock & Inventory Management";

        ws.Cell("C2").Style.Font.FontSize = 10;
        ws.Cell("C2").Style.Font.FontColor =
            XLColor.FromHtml(muted);

        ws.Cell("C2").Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Center;

        ws.Range("I1:K1").Merge();
        ws.Cell("I1").Value =
            $"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}";

        ws.Cell("I1").Style.Font.FontColor =
            XLColor.FromHtml(muted);

        ws.Cell("I1").Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        ws.Range("I2:K2").Merge();
        ws.Cell("I2").Value = "All connector records";

        ws.Cell("I2").Style.Font.FontColor =
            XLColor.FromHtml(muted);

        ws.Cell("I2").Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        ws.Row(1).Height = 27;
        ws.Row(2).Height = 21;

        // NAVY DIVIDER
        ws.Range("A3:K3").Style.Border.BottomBorder =
            XLBorderStyleValues.Medium;

        ws.Range("A3:K3").Style.Border.BottomBorderColor =
            XLColor.FromHtml(navy);

        // SUMMARY CARDS
        void Card(
            int from,
            int to,
            string label,
            int value,
            string color)
        {
            var heading = ws.Range(5, from, 5, to).Merge();

            heading.FirstCell().Value = label;
            heading.Style.Font.Bold = true;
            heading.Style.Font.FontSize = 9;
            heading.Style.Font.FontColor =
                XLColor.FromHtml(muted);

            heading.Style.Fill.BackgroundColor =
                XLColor.White;

            var body = ws.Range(6, from, 6, to).Merge();

            body.FirstCell().Value = value;
            body.Style.NumberFormat.Format = "#,##0";
            body.Style.Font.Bold = true;
            body.Style.Font.FontSize = 16;
            body.Style.Font.FontColor =
                XLColor.FromHtml(color);

            var box = ws.Range(5, from, 6, to);

            box.Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Center;

            box.Style.Alignment.Vertical =
                XLAlignmentVerticalValues.Center;

            box.Style.Border.OutsideBorder =
                XLBorderStyleValues.Thin;

            box.Style.Border.OutsideBorderColor =
                XLColor.FromHtml(color);
        }

        Card(1, 2, "TOTAL CONNECTORS", data.Count, purple);
        Card(3, 4, "AVAILABLE STOCK", totalStock, blue);
        Card(5, 6, "LOW STOCK ITEMS", lowStock, red);
        Card(7, 8, "SAFE STOCK ITEMS", safeStock, green);
        Card(9, 11, "ACTIVE CONNECTORS", activeConnectors, amber);

        ws.Row(5).Height = 21;
        ws.Row(6).Height = 28;

        // TABLE HEADERS
        const int headerRow = 8;

        string[] headers =
        {
            "S.NO",
            "TESTING STATION",
            "PROJECT",
            "CONNECTOR TYPE",
            "SPARE ITEM",
            "LIFE CYCLE",
            "AVAILABLE STOCK",
            "ALERT MIN",
            "UNIT COST (INR)",
            "UNIT COST (CNY)",
            "STATUS"
        };

        for (int i = 0; i < headers.Length; i++)
            ws.Cell(headerRow, i + 1).Value = headers[i];

        var headerRange = ws.Range(headerRow, 1, headerRow, 11);

        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontColor = XLColor.White;
        headerRange.Style.Fill.BackgroundColor =
            XLColor.FromHtml(navy);

        headerRange.Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Center;

        headerRange.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        headerRange.Style.Alignment.WrapText = true;

        ws.Row(headerRow).Height = 30;

        // DATA ROWS
        int row = headerRow + 1;
        int serial = 1;

        foreach (var item in data)
        {
            ws.Cell(row, 1).Value = serial;
            ws.Cell(row, 2).Value = item.StationProfile ?? "";
            ws.Cell(row, 3).Value = item.ProjectCode ?? "";
            ws.Cell(row, 4).Value = item.ConnectorCodeType ?? "";
            ws.Cell(row, 5).Value = item.DescriptionPartNo ?? "";
            ws.Cell(row, 6).Value = item.LifeCycleLimit ?? "";
            ws.Cell(row, 7).Value = item.BaseStock;
            ws.Cell(row, 8).Value = item.AlertThreshold;
            ws.Cell(row, 9).Value = item.UnitCostINR;
            ws.Cell(row, 10).Value = item.UnitCostCNY ?? 0;

            bool isLow = string.Equals(
                item.StockStatus?.Trim(),
                "LOW STOCK",
                StringComparison.OrdinalIgnoreCase);

            ws.Cell(row, 11).Value = isLow ? "LOW STOCK" : "SAFE";

            // Alternating row colours
            if (serial % 2 == 0)
            {
                ws.Range(row, 1, row, 11)
                    .Style.Fill.BackgroundColor =
                    XLColor.FromHtml("#F5F7FB");
            }

            // Currency formatting
            ws.Cell(row, 9).Style.NumberFormat.Format =
                "₹#,##0.00";

            ws.Cell(row, 10).Style.NumberFormat.Format =
                "¥#,##0.00";

            // Stock status colours
            ws.Cell(row, 11).Style.Font.Bold = true;

            ws.Cell(row, 11).Style.Font.FontColor =
                XLColor.FromHtml(isLow ? red : green);

            ws.Cell(row, 11).Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Center;

            ws.Cell(row, 5).Style.Font.Bold = true;
            ws.Cell(row, 7).Style.Font.Bold = true;

            row++;
            serial++;
        }

        // TABLE BORDERS
        var tableRange = ws.Range(
            headerRow,
            1,
            Math.Max(headerRow, row - 1),
            11);

        tableRange.Style.Border.OutsideBorder =
            XLBorderStyleValues.Thin;

        tableRange.Style.Border.InsideBorder =
            XLBorderStyleValues.Thin;

        tableRange.Style.Border.OutsideBorderColor =
            XLColor.FromHtml(border);

        tableRange.Style.Border.InsideBorderColor =
            XLColor.FromHtml(border);

        tableRange.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        // GRAND TOTAL
        int totalRow = row + 1;

        ws.Range(totalRow, 1, totalRow, 6).Merge();

        ws.Cell(totalRow, 1).Value = "GRAND TOTAL";

        ws.Cell(totalRow, 1).Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        ws.Cell(totalRow, 1).Style.Font.Bold = true;

        ws.Cell(totalRow, 7).Value = totalStock;
        ws.Cell(totalRow, 7).Style.Font.Bold = true;

        var totalRange = ws.Range(totalRow, 1, totalRow, 11);

        totalRange.Style.Fill.BackgroundColor =
            XLColor.FromHtml("#E0E7FF");

        totalRange.Style.Font.FontColor =
            XLColor.FromHtml(navy);

        totalRange.Style.Border.OutsideBorder =
            XLBorderStyleValues.Thin;

        totalRange.Style.Border.OutsideBorderColor =
            XLColor.FromHtml("#C7D2FE");

        totalRange.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        ws.Row(totalRow).Height = 25;

        // FILTER AND FREEZE
        if (data.Count > 0)
        {
            ws.Range(headerRow, 1, row - 1, 11).SetAutoFilter();
        }

        ws.SheetView.FreezeRows(headerRow);

        // PRINT SETTINGS
        ws.PageSetup.PageOrientation =
            XLPageOrientation.Landscape;

        ws.PageSetup.PaperSize =
            XLPaperSize.A4Paper;

        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.PagesWide = 1;

        ws.PageSetup.Margins.Top = 0.3;
        ws.PageSetup.Margins.Bottom = 0.3;
        ws.PageSetup.Margins.Left = 0.25;
        ws.PageSetup.Margins.Right = 0.25;

        // FOOTER
        ws.PageSetup.Footer.Left.AddText(
            "Foxlink Testing Spare Management System");

        ws.PageSetup.Footer.Right.AddText(
            "Page &P of &N");

        // DOWNLOAD
        using var stream = new MemoryStream();

        workbook.SaveAs(stream);

        return File(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MasterConnector_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Master Connector Excel export failed: {ex}");

        TempData["ErrorMessage"] =
            "Unable to export the Master Connector Excel report.";

        return RedirectToAction(nameof(Index));
    }
}

        [HttpGet]
        public async Task<IActionResult> ExportPdf()
        {
            try
            {
                var result = await GetMasterConnectors(1, 100000);
                var data = result.Connectors;

                QuestPDF.Settings.License = LicenseType.Community;
                QuestPDF.Settings.UseSystemFonts = true;
                QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

                const string navy = "#1E2A78";
                const string purple = "#6D28D9";
                const string blue = "#2563EB";
                const string red = "#DC2626";
                const string green = "#15803D";
                const string muted = "#64748B";
                const string border = "#E2E8F0";

                int totalStock = data.Sum(x => x.BaseStock);
                int lowStock = data.Count(x =>
                    string.Equals(x.StockStatus?.Trim(), "LOW STOCK",
                        StringComparison.OrdinalIgnoreCase));
                int safeStock = data.Count - lowStock;
                int activeConnectors = data.Count(x => x.IsActive);

                string logoPath = Path.Combine(
                    _environment.WebRootPath,
                    "images",
                    "Foxlink-logo.png");

                byte[]? logo = System.IO.File.Exists(logoPath)
                    ? await System.IO.File.ReadAllBytesAsync(logoPath)
                    : null;

                byte[] pdf = Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4.Landscape());
                        page.Margin(18);
                        page.PageColor(Colors.White);

                        page.DefaultTextStyle(x =>
                            x.FontSize(7)
                             .FontFamily("Lato", "Segoe UI Symbol")
                             .FontColor("#0F172A"));

                        // HEADER
                        page.Header().PaddingBottom(8).Column(header =>
                        {
                            header.Item().Row(row =>
                            {
                                row.ConstantItem(150)
                                    .Height(42)
                                    .AlignMiddle()
                                    .Element(e =>
                                    {
                                        if (logo != null)
                                            e.Image(logo).FitArea();
                                        else
                                            e.Text("FOXLINK")
                                                .FontSize(18)
                                                .Bold()
                                                .FontColor(navy);
                                    });

                                row.RelativeItem()
                                    .AlignMiddle()
                                    .Column(title =>
                                    {
                                        title.Item()
                                            .AlignCenter()
                                            .Text("MASTER CONNECTOR INVENTORY REPORT")
                                            .FontSize(15)
                                            .Bold()
                                            .FontColor(navy);

                                        title.Item()
                                            .AlignCenter()
                                            .Text("Connector Stock & Inventory Management")
                                            .FontSize(9)
                                            .FontColor(muted);
                                    });

                                row.ConstantItem(170)
                                    .AlignMiddle()
                                    .Column(info =>
                                    {
                                        info.Item()
                                            .AlignRight()
                                            .Text($"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}")
                                            .FontColor(muted);

                                        info.Item()
                                            .AlignRight()
                                            .Text("All connector records")
                                            .FontColor(muted);
                                    });
                            });

                            header.Item()
                                .PaddingTop(6)
                                .LineHorizontal(2)
                                .LineColor(navy);
                        });

                        // REPORT CONTENT
                        page.Content().Column(content =>
                        {
                            // SUMMARY CARDS
                            content.Item().PaddingBottom(10).Row(row =>
                            {
                                row.Spacing(8);

                                void Card(string label, string value, string color)
                                {
                                    row.RelativeItem()
                                        .Border(1)
                                        .BorderColor(border)
                                        .BorderLeft(4)
                                        .BorderColor(color)
                                        .PaddingVertical(7)
                                        .PaddingHorizontal(8)
                                        .Column(card =>
                                        {
                                            card.Item()
                                                .Text(label)
                                                .FontSize(7)
                                                .Bold()
                                                .FontColor(muted);

                                            card.Item()
                                                .Text(value)
                                                .FontSize(14)
                                                .Bold()
                                                .FontColor(color);
                                        });
                                }

                                Card("TOTAL CONNECTORS", data.Count.ToString("N0"), purple);
                                Card("AVAILABLE STOCK", totalStock.ToString("N0"), blue);
                                Card("LOW STOCK ITEMS", lowStock.ToString("N0"), red);
                                Card("SAFE STOCK ITEMS", safeStock.ToString("N0"), green);
                                Card("ACTIVE CONNECTORS", activeConnectors.ToString("N0"), "#B45309");
                            });

                            // INVENTORY TABLE
                            content.Item().Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    columns.ConstantColumn(24);       // S.No
                                    columns.RelativeColumn(1.1f);     // Station
                                    columns.RelativeColumn(0.8f);     // Project
                                    columns.RelativeColumn(1.1f);     // Connector type
                                    columns.RelativeColumn(2.0f);     // Spare item
                                    columns.RelativeColumn(0.9f);     // Life cycle
                                    columns.ConstantColumn(42);       // Stock
                                    columns.ConstantColumn(42);       // Alert
                                    columns.ConstantColumn(65);       // INR
                                    columns.ConstantColumn(65);       // CNY
                                    columns.ConstantColumn(55);       // Status
                                });

                                table.Header(header =>
                                {
                                    string[] headers =
                                    {
                                "S.NO",
                                "TESTING STATION",
                                "PROJECT",
                                "CONNECTOR TYPE",
                                "SPARE ITEM",
                                "LIFE CYCLE",
                                "STOCK",
                                "ALERT MIN",
                                "UNIT COST (INR)",
                                "UNIT COST (CNY)",
                                "STATUS"
                            };

                                    foreach (string heading in headers)
                                    {
                                        header.Cell()
                                            .Background(navy)
                                            .PaddingVertical(7)
                                            .PaddingHorizontal(3)
                                            .AlignCenter()
                                            .AlignMiddle()
                                            .Text(heading)
                                            .FontSize(6.5f)
                                            .Bold()
                                            .FontColor(Colors.White);
                                    }
                                });

                                if (data.Count == 0)
                                {
                                    table.Cell()
                                        .ColumnSpan(11)
                                        .Padding(15)
                                        .AlignCenter()
                                        .Text("No connector records found.")
                                        .FontColor(muted);
                                }

                                int serial = 0;

                                foreach (var item in data)
                                {
                                    serial++;

                                    string background = serial % 2 == 0
                                        ? "#F5F7FB"
                                        : "#FFFFFF";

                                    bool isLow = string.Equals(
                                        item.StockStatus?.Trim(),
                                        "LOW STOCK",
                                        StringComparison.OrdinalIgnoreCase);

                                    void Cell(string value, bool bold = false)
                                    {
                                        var text = table.Cell()
                                            .Background(background)
                                            .BorderBottom(0.5f)
                                            .BorderColor(border)
                                            .PaddingVertical(6)
                                            .PaddingHorizontal(3)
                                            .AlignMiddle()
                                            .Text(value ?? "");

                                        if (bold)
                                            text.Bold();
                                    }

                                    Cell(serial.ToString());
                                    Cell(item.StationProfile ?? "");
                                    Cell(item.ProjectCode ?? "");
                                    Cell(item.ConnectorCodeType ?? "");
                                    Cell(item.DescriptionPartNo ?? "", true);
                                    Cell(item.LifeCycleLimit ?? "");
                                    Cell(item.BaseStock.ToString("N0"), true);
                                    Cell(item.AlertThreshold.ToString("N0"));
                                    Cell("₹" + item.UnitCostINR.ToString("N2"));
                                    Cell(item.UnitCostCNY.HasValue
                                        ? "¥" + item.UnitCostCNY.Value.ToString("N2")
                                        : "-");

                                    table.Cell()
                                        .Background(background)
                                        .BorderBottom(0.5f)
                                        .BorderColor(border)
                                        .Padding(5)
                                        .AlignMiddle()
                                        .AlignCenter()
                                        .Text(isLow ? "LOW STOCK" : "SAFE")
                                        .FontSize(6.5f)
                                        .Bold()
                                        .FontColor(isLow ? red : green);
                                }

                                // GRAND TOTAL
                                table.Cell()
                                    .ColumnSpan(6)
                                    .Background("#E0E7FF")
                                    .Padding(7)
                                    .AlignRight()
                                    .Text("GRAND TOTAL")
                                    .Bold()
                                    .FontColor(navy);

                                table.Cell()
                                    .Background("#E0E7FF")
                                    .Padding(7)
                                    .AlignCenter()
                                    .Text(totalStock.ToString("N0"))
                                    .Bold()
                                    .FontColor(navy);

                                table.Cell()
                                    .ColumnSpan(4)
                                    .Background("#E0E7FF")
                                    .Padding(7)
                                    .Text("");
                            });
                        });

                        // FOOTER
                        page.Footer()
                            .PaddingTop(5)
                            .Row(row =>
                            {
                                row.RelativeItem()
                                    .Text("Foxlink Testing Spare Management System")
                                    .FontSize(7)
                                    .FontColor(muted);

                                row.ConstantItem(120)
                                    .AlignRight()
                                    .Text(text =>
                                    {
                                        text.DefaultTextStyle(x =>
                                            x.FontSize(7).FontColor(muted));

                                        text.Span("Page ");
                                        text.CurrentPageNumber();
                                        text.Span(" of ");
                                        text.TotalPages();
                                    });
                            });
                    });
                }).GeneratePdf();

                return File(
                    pdf,
                    "application/pdf",
                    $"MasterConnector_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Master Connector PDF export failed: {ex}");

                TempData["ErrorMessage"] =
                    "Unable to export the Master Connector PDF.";

                return RedirectToAction(nameof(Index));
            }
        }

        private async Task<(List<MasterConnector> Connectors, int TotalRecords)>
            GetMasterConnectors(int pageNumber, int pageSize)
        {
            var list = new List<MasterConnector>();
            int totalRecords = 0;

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.GetMasterConnectorReport", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@PageNumber", SqlDbType.Int).Value = pageNumber;
            command.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;

            SqlParameter totalRecordsParameter = command.Parameters.Add("@TotalRecords", SqlDbType.Int);
            totalRecordsParameter.Direction = ParameterDirection.Output;

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                list.Add(MapConnector(reader));
            }

            await reader.CloseAsync();

            if (totalRecordsParameter.Value != DBNull.Value)
            {
                totalRecords = Convert.ToInt32(totalRecordsParameter.Value);
            }

            return (list, totalRecords);
        }

        private async Task<MasterConnector?> GetMasterConnectorById(int id)
        {
            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.GetMasterConnectorById", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                return MapConnector(reader);
            }

            return null;
        }


        private MasterConnector MapConnector(SqlDataReader reader)
        {
            return new MasterConnector
            {
                Id = Convert.ToInt32(reader["Id"]),

                StationProfile = reader["StationProfile"]?.ToString() ?? "",
                ProjectCode = reader["ProjectCode"] == DBNull.Value
                    ? ""
                    : reader["ProjectCode"].ToString() ?? "",

                ConnectorCodeType = reader["ConnectorCodeType"]?.ToString() ?? "",

                DescriptionPartNo = reader["DescriptionPartNo"]?.ToString() ?? "",

                PhotoPath = reader["PhotoPath"] == DBNull.Value
                    ? null
                    : reader["PhotoPath"].ToString(),

                LifeCycleLimit = reader["LifeCycleLimit"] == DBNull.Value
                    ? null
                    : reader["LifeCycleLimit"].ToString(),

                BaseStock = Convert.ToInt32(reader["BaseStock"]),

                AlertThreshold = Convert.ToInt32(reader["AlertThreshold"]),

                UnitCostINR = Convert.ToDecimal(reader["UnitCostINR"]),

                UnitCostCNY = reader["UnitCostCNY"] == DBNull.Value
                    ? null
                    : Convert.ToDecimal(reader["UnitCostCNY"]),

                StockStatus = reader["StockStatus"] == DBNull.Value
                    ? null
                    : reader["StockStatus"].ToString(),

                IsActive = reader["IsActive"] == DBNull.Value
                    ? true
                    : Convert.ToBoolean(reader["IsActive"]),

                CreatedBy = reader["CreatedBy"] == DBNull.Value
                    ? null
                    : reader["CreatedBy"].ToString(),

                CreatedDate = reader["CreatedDate"] == DBNull.Value
                    ? DateTime.MinValue
                    : Convert.ToDateTime(reader["CreatedDate"])
            };
        }


        private void ValidateConnector(MasterConnectorViewModel model)
        {
            if (model.Connector == null)
            {
                ModelState.AddModelError("", "Connector information is required.");
                return;
            }

            if (string.IsNullOrWhiteSpace(model.Connector.StationProfile))
                ModelState.AddModelError("Connector.StationProfile", "Testing Station Profile is required.");

            //if (string.IsNullOrWhiteSpace(model.Connector.ConnectorCodeType))
            //    ModelState.AddModelError("Connector.ConnectorCodeType", "Connector Code Type is required.");

            if (string.IsNullOrWhiteSpace(model.Connector.DescriptionPartNo))
                ModelState.AddModelError("Connector.DescriptionPartNo", "Description / Part No is required.");

            if (model.Connector.BaseStock < 0)
                ModelState.AddModelError("Connector.BaseStock", "Base stock cannot be negative.");

            if (model.Connector.AlertThreshold < 0)
                ModelState.AddModelError("Connector.AlertThreshold", "Alert threshold cannot be negative.");

            if (model.Connector.UnitCostINR < 0)
                ModelState.AddModelError("Connector.UnitCostINR", "Unit cost cannot be negative.");

            if (model.Connector.UnitCostCNY.HasValue && model.Connector.UnitCostCNY.Value < 0)
                ModelState.AddModelError("Connector.UnitCostCNY", "CNY cost cannot be negative.");
        }


        private async Task<string?> SavePhotoAsync(IFormFile photoFile)
        {
            const long maxSize = 5 * 1024 * 1024;

            if (photoFile.Length > maxSize)
            {
                ModelState.AddModelError("PhotoFile", "Image size cannot exceed 5 MB.");
                return null;
            }

            string[] allowedExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

            string extension = Path.GetExtension(photoFile.FileName).ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
            {
                ModelState.AddModelError("PhotoFile", "Only JPG, JPEG, PNG and WEBP images are allowed.");
                return null;
            }

            string uploadFolder = Path.Combine(_environment.WebRootPath, "uploads", "connectors");

            Directory.CreateDirectory(uploadFolder);

            string fileName = $"{Guid.NewGuid():N}{extension}";

            string filePath = Path.Combine(uploadFolder, fileName);

            await using FileStream stream = new FileStream(filePath, FileMode.CreateNew);

            await photoFile.CopyToAsync(stream);

            return $"/uploads/connectors/{fileName}";
        }

        private string GetConnectionString()
        {
            string? connectionString = _configuration.GetConnectionString("DefaultConnection");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("DefaultConnection was not found.");
            }

            return connectionString;
        }


        private async Task LoadConnectorReport(
            MasterConnectorViewModel model)
        {
            int pageNumber = model.CurrentPage < 1
                ? 1
                : model.CurrentPage;

            const int pageSize = 15;

            model.CurrentPage = pageNumber;
            model.PageSize = pageSize;

            var result = await GetMasterConnectors(
                pageNumber,
                pageSize);

            model.Connectors = result.Connectors;
            model.TotalRecords = result.TotalRecords;

            if (model.TotalRecords > 0 &&
                model.CurrentPage > model.TotalPages)
            {
                model.CurrentPage = model.TotalPages;

                result = await GetMasterConnectors(
                    model.CurrentPage,
                    pageSize);

                model.Connectors = result.Connectors;
                model.TotalRecords = result.TotalRecords;
            }
        }



        private async Task LoadProjects(MasterConnectorViewModel model)
        {
            model.Projects = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand(@"
            SELECT ProjectCode
            FROM dbo.ProjectMaster
            WHERE IsActive = 1
            ORDER BY ProjectCode;", connection);

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                string projectCode = reader["ProjectCode"]?.ToString() ?? "";

                if (!string.IsNullOrWhiteSpace(projectCode))
                {
                    model.Projects.Add(
                        new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                        {
                            Value = projectCode,
                            Text = projectCode
                        });
                }
            }
        }


        [HttpGet]
        public async Task<IActionResult> PurchaseHistory(int id)
        {
            if (id <= 0)
                return BadRequest("Invalid connector ID.");

            try
            {
                var connector = await GetMasterConnectorById(id);

                if (connector == null)
                    return NotFound("Connector not found.");

                var history = new List<object>();
                string connectionString = GetConnectionString();

                for (int year = 2000; year <= DateTime.Today.Year; year++)
                {
                    using SqlConnection connection = new SqlConnection(connectionString);

                    using SqlCommand command =
                        new SqlCommand("dbo.GetPrPoReport", connection);

                    command.CommandType = CommandType.StoredProcedure;

                    command.Parameters.Add("@Year", SqlDbType.Int).Value = year;
                    command.Parameters.Add("@PageNumber", SqlDbType.Int).Value = 1;
                    command.Parameters.Add("@PageSize", SqlDbType.Int).Value = 10000;

                    SqlParameter totalParam =
                        command.Parameters.Add("@TotalRecords", SqlDbType.Int);

                    totalParam.Direction = ParameterDirection.Output;

                    await connection.OpenAsync();

                    using SqlDataReader reader = await command.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        string projectCode =
                            reader["ProjectCode"]?.ToString()?.Trim() ?? "";

                        string assetTarget =
                            reader["AssetTarget"]?.ToString()?.Trim() ?? "";

                        if (!string.Equals(
                                projectCode,
                                connector.ProjectCode?.Trim(),
                                StringComparison.OrdinalIgnoreCase)
                            ||
                            !string.Equals(
                                assetTarget,
                                connector.DescriptionPartNo?.Trim(),
                                StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        history.Add(new
                        {
                            date = Convert.ToDateTime(reader["RequisitionDate"])
                                .ToString("yyyy-MM-dd"),

                            prNo = reader["PrNumber"]?.ToString() ?? "",

                            quantity = reader["Quantity"] == DBNull.Value
                                ? 0
                                : Convert.ToInt32(reader["Quantity"]),

                            totalCost = "₹" +
                                Convert.ToDecimal(reader["TotalCost"]).ToString("N2"),

                            status = reader["PoStatus"]?.ToString() ?? ""
                        });
                    }
                }

                return Json(history);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(
                    $"Master Connector PurchaseHistory failed for ID {id}: {ex}");

                return StatusCode(
                    500,
                    new { message = "Unable to load connector purchase history." });
            }
        }

        private async Task LoadTestingStations()
        {
            var stations = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand(@"
        SELECT StationCode
        FROM dbo.TestingStation
        WHERE IsActive = 1
        ORDER BY StationCode;", connection);

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                string stationCode = reader["StationCode"]?.ToString() ?? "";

                if (!string.IsNullOrWhiteSpace(stationCode))
                {
                    stations.Add(new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                    {
                        Value = stationCode,
                        Text = stationCode
                    });
                }
            }

            ViewBag.TestingStations = stations;
        }
    }
}