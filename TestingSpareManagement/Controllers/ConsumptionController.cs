using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using TestingSpareManagement.Models;
using TestingSpareManagement.Services;
using CommandType = System.Data.CommandType;
using ParameterDirection = System.Data.ParameterDirection;
// Aliases to avoid SqlDbType conflict
using SqlDbType = System.Data.SqlDbType;

namespace TestingSpareManagement.Controllers
{
    public class ConsumptionController : Controller
    {
        private readonly IConfiguration _configuration;
        private readonly ExchangeRateService _exchangeRateService;
        private readonly IWebHostEnvironment _environment;

        public ConsumptionController(
         IConfiguration configuration,
         ExchangeRateService exchangeRateService,
         IWebHostEnvironment environment)
        {
            _environment = environment;
            _configuration = configuration;
            _exchangeRateService = exchangeRateService;
        }

        [HttpGet]
        public async Task<IActionResult> DailyConsumption(int pageNumber = 1, int pageSize = 15, string? filterDate = null)
        {
            if (pageNumber < 1)
                pageNumber = 1;

            pageSize = 15;

            var model = new DailyConsumptionViewModel
            {
                SelectedDate = string.IsNullOrEmpty(filterDate)
                    ? DateTime.Today
                    : DateTime.Parse(filterDate),
                CurrentPage = pageNumber,
                PageSize = pageSize,
                FilterDate = filterDate
            };

            model.AvailableDates = await GetDistinctConsumptionDates();

            var (records, totalRecords) = await GetDailyConsumptions(pageNumber, pageSize, filterDate);

            model.Consumptions = records;
            model.TotalRecords = totalRecords;

            if (model.TotalRecords > 0 && pageNumber > model.TotalPages)
            {
                return RedirectToAction(nameof(DailyConsumption), new
                {
                    pageNumber = model.TotalPages,
                    pageSize = 15,
                    filterDate = filterDate
                });
            }

            model.ProjectCodes = await GetProjectCodes();
            model.EquipmentStations = await GetEquipmentStations();
            ViewBag.AssetTargets = await GetMasterConnectorDescriptions();
            model.DriEngineers = await GetDriEngineers();
            model.LineTargets = await GetLineTargets();

            return View(model);
        }


        private async Task<List<string>> GetMasterConnectorDescriptions()
        {
            var descriptions = new List<string>();

            using SqlConnection connection =
                new SqlConnection(GetConnectionString());

            const string query = @"
        SELECT SpareItem
        FROM
        (
            SELECT DISTINCT
                LTRIM(RTRIM(DescriptionPartNo)) AS SpareItem
            FROM dbo.MasterConnector
            WHERE IsActive = 1
              AND DescriptionPartNo IS NOT NULL
              AND LTRIM(RTRIM(DescriptionPartNo)) <> ''

            UNION

            SELECT DISTINCT
                LTRIM(RTRIM(TestItemName)) AS SpareItem
            FROM dbo.EquipmentConsumable
            WHERE IsActive = 1
              AND TestItemName IS NOT NULL
              AND LTRIM(RTRIM(TestItemName)) <> ''
        ) AS SpareItems
        ORDER BY SpareItem;";

            using SqlCommand command = new SqlCommand(query, connection);

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                string item = reader["SpareItem"]?.ToString()?.Trim() ?? "";

                if (!string.IsNullOrWhiteSpace(item))
                    descriptions.Add(item);
            }

            return descriptions;
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LogUsage(DailyConsumptionViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model.WorkingShift))
                model.WorkingShift = "Shift-A (Day Shift)";

            // These are not required user input when adding a record
            string[] ignore = { "Id", "Brand", "PartNumber", "FilterDate", "AvailableDates",
                        "Consumptions", "ProjectCodes", "EquipmentStations",
                        "DriEngineers", "LineTargets" };
            foreach (var key in ignore)
                ModelState.Remove(key);

            if (!ModelState.IsValid)
            {
                await ReloadViewModelData(model);
                return View("DailyConsumption", model);
            }

            try
            {
                using SqlConnection connection = new SqlConnection(GetConnectionString());
                using SqlCommand command = new SqlCommand("dbo.InsertDailyConsumption", connection);
                command.CommandType = CommandType.StoredProcedure;

                command.Parameters.Add("@ConsumptionDate", SqlDbType.Date).Value = model.SelectedDate;
                command.Parameters.Add("@WorkingShift", SqlDbType.NVarChar, 50).Value = model.WorkingShift;
                command.Parameters.Add("@ProjectCode", SqlDbType.NVarChar, 50).Value = model.ProjectCode;
                command.Parameters.Add("@SpareDetails", SqlDbType.NVarChar, 100).Value = model.SpareDetails;
                command.Parameters.Add("@Brand", SqlDbType.NVarChar, 100).Value =
                    string.IsNullOrWhiteSpace(model.Brand) ? DBNull.Value : model.Brand.Trim();
                command.Parameters.Add("@PartNumber", SqlDbType.NVarChar, 100).Value =
                    string.IsNullOrWhiteSpace(model.PartNumber) ? DBNull.Value : model.PartNumber.Trim();
                command.Parameters.Add("@EquipmentStation", SqlDbType.NVarChar, 50).Value = model.EquipmentStation;
                command.Parameters.Add("@QuantityUsed", SqlDbType.Int).Value = model.QuantityUsed;
                command.Parameters.Add("@LineTarget", SqlDbType.NVarChar, 50).Value = model.LineTarget;
                command.Parameters.Add("@DriEngineer", SqlDbType.NVarChar, 100).Value = model.DriEngineer;
                command.Parameters.Add("@CreatedBy", SqlDbType.NVarChar, 100).Value =
                    HttpContext.Session.GetString("EmployeeName") ?? "System";
                // Unit costs are not sent: your procedure reads them from the master tables

                await connection.OpenAsync();
                await command.ExecuteNonQueryAsync();

                TempData["SuccessMessage"] = "Usage entry logged successfully!";
                return RedirectToAction(nameof(DailyConsumption));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", "Not saved: " + ex.Message);
                await ReloadViewModelData(model);
                return View("DailyConsumption", model);
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(
     int id,
     DailyConsumptionViewModel model)
        {
            // Safety net — default shift if empty
            if (string.IsNullOrWhiteSpace(model.WorkingShift))
                model.WorkingShift = "Shift-A (Day Shift)";

            if (id <= 0 || !ModelState.IsValid)
            {
                TempData["ErrorMessage"] =
                    "❌ Invalid data. Please check your inputs.";

                return RedirectToAction(nameof(DailyConsumption));
            }

            try
            {
                string connectionString = GetConnectionString();

                decimal? unitCostINR =
                    await GetUnitCostFromMaster(
                        model.SpareDetails,
                        connectionString);

                decimal? unitCostCNY = null;

                if (unitCostINR.HasValue)
                {
                    var exchangeResult =
                        await _exchangeRateService.GetInrToCnyRateAsync(
                            model.SelectedDate);

                    decimal exchangeRate = exchangeResult.Rate;

                    unitCostCNY =
                        Math.Round(
                            unitCostINR.Value * exchangeRate,
                            4,
                            MidpointRounding.AwayFromZero);
                }

                using SqlConnection connection =
                    new SqlConnection(connectionString);

                using SqlCommand command =
                    new SqlCommand(
                        "dbo.UpdateDailyConsumption",
                        connection);

                command.CommandType =
                    CommandType.StoredProcedure;

                command.Parameters.Add("@Id", SqlDbType.Int)
                    .Value = id;

                command.Parameters.Add("@ConsumptionDate", SqlDbType.Date)
                    .Value = model.SelectedDate;

                command.Parameters.Add("@WorkingShift", SqlDbType.NVarChar, 50)
                    .Value = model.WorkingShift;

                command.Parameters.Add("@ProjectCode", SqlDbType.NVarChar, 50)
                    .Value = model.ProjectCode;

                command.Parameters.Add("@SpareDetails", SqlDbType.NVarChar, 100)
                    .Value = model.SpareDetails;

                command.Parameters.Add("@EquipmentStation", SqlDbType.NVarChar, 50)
                    .Value = model.EquipmentStation;

                command.Parameters.Add("@Brand", SqlDbType.NVarChar, 100)
    .Value = string.IsNullOrWhiteSpace(model.Brand)
        ? DBNull.Value
        : model.Brand.Trim();

                command.Parameters.Add("@PartNumber", SqlDbType.NVarChar, 100)
                    .Value = string.IsNullOrWhiteSpace(model.PartNumber)
                        ? DBNull.Value
                        : model.PartNumber.Trim();

                command.Parameters.Add("@QuantityUsed", SqlDbType.Int)
                    .Value = model.QuantityUsed;

                command.Parameters.Add("@LineTarget", SqlDbType.NVarChar, 50)
                    .Value = model.LineTarget;

                command.Parameters.Add("@DriEngineer", SqlDbType.NVarChar, 100)
                    .Value = model.DriEngineer;

                command.Parameters.Add("@UnitCostINR", SqlDbType.Decimal)
                    .Value = unitCostINR.HasValue
                        ? unitCostINR.Value
                        : DBNull.Value;

                command.Parameters.Add("@UnitCostCNY", SqlDbType.Decimal)
                    .Value = unitCostCNY.HasValue
                        ? unitCostCNY.Value
                        : DBNull.Value;

                command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100)
                    .Value =
                        HttpContext.Session.GetString("EmployeeName")
                        ?? "System";

                await connection.OpenAsync();

                await command.ExecuteNonQueryAsync();

                TempData["SuccessMessage"] =
                    "Usage entry updated successfully!";

                return RedirectToAction(nameof(DailyConsumption));
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] =
                    $"Unable to update usage entry: {ex.Message}";

                return RedirectToAction(nameof(DailyConsumption));
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            if (id <= 0) return BadRequest();

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);
            using SqlCommand command = new SqlCommand("dbo.DeleteDailyConsumption", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
            command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100).Value =
                HttpContext.Session.GetString("EmployeeName") ?? "System";

            await connection.OpenAsync();
            await command.ExecuteNonQueryAsync();

            TempData["SuccessMessage"] = "✅ Usage entry deleted successfully.";
            return RedirectToAction(nameof(DailyConsumption));
        }


        [HttpGet]
        public async Task<IActionResult> GetItemForEdit(int id)
        {
            if (id <= 0) return BadRequest();

            var item = await GetConsumptionById(id);
            if (item == null) return NotFound();

            return Json(item);
        }


        [HttpGet]
        public async Task<IActionResult> ExportExcel(string? filterDate = null)
        {
            // Fetch ALL records (not just current page)
            var (records, _) = await GetDailyConsumptions(1, 100000, filterDate);

            var bytes = ConsumptionReport.Excel(records, filterDate, FindLogo());

            string fileName = $"Daily_Consumption_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
            return File(bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }


        [HttpGet]
        public async Task<IActionResult> ExportPdf(string? filterDate = null)
        {
            var (records, _) = await GetDailyConsumptions(1, 100000, filterDate);

            var logoPath = FindLogo();
            byte[]? logo = logoPath == null ? null : await System.IO.File.ReadAllBytesAsync(logoPath);

            var bytes = ConsumptionReport.Pdf(records, filterDate, logo);

            string fileName = $"Daily_Consumption_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
            return File(bytes, "application/pdf", fileName);
        }


        // wwwroot/images/Foxlink-logo.png
        private string? FindLogo()
        {
            var path = Path.Combine(_environment.WebRootPath, "images", "Foxlink-logo.png");
            return System.IO.File.Exists(path) ? path : null;
        }


        private async Task<decimal?> GetUnitCostFromMaster(string spareDetails, string connectionString)
        {
            try
            {
                using SqlConnection connection = new SqlConnection(connectionString);
                using SqlCommand command = new SqlCommand(
                    @"SELECT TOP 1 UnitCostINR 
              FROM MasterConnectors 
              WHERE AssetKey LIKE @Key OR Description LIKE @Desc",
                    connection);
                command.Parameters.AddWithValue("@Key", spareDetails + "%");
                command.Parameters.AddWithValue("@Desc", "%" + spareDetails + "%");

                await connection.OpenAsync();
                var result = await command.ExecuteScalarAsync();

                if (result != null && result != DBNull.Value)
                    return Convert.ToDecimal(result);

                return 1500.00m;
            }
            catch
            {
                return 1500.00m;
            }
        }


        private async Task<List<string>> GetDistinctConsumptionDates()
        {
            var dates = new List<string>();
            string connectionString = GetConnectionString();

            try
            {
                using SqlConnection connection = new SqlConnection(connectionString);
                using SqlCommand command = new SqlCommand(
                    "SELECT DISTINCT CONVERT(VARCHAR(10), ConsumptionDate, 120) AS DateStr " +
                    "FROM DailyConsumption WHERE IsActive = 1 ORDER BY DateStr DESC",
                    connection);
                await connection.OpenAsync();

                using SqlDataReader reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    dates.Add(reader["DateStr"].ToString() ?? "");
            }
            catch { /* Silent fail — return empty list */ }

            return dates;
        }



        private async Task<List<string>> GetProjectCodes()
        {
            var list = new List<string>();
            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            string query = @"
                SELECT ProjectCode
                FROM dbo.ProjectMaster
                WHERE IsActive = 1
                ORDER BY ProjectCode;";

            using SqlCommand command = new SqlCommand(query, connection);

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                string projectCode = reader["ProjectCode"]?.ToString() ?? "";

                if (!string.IsNullOrWhiteSpace(projectCode))
                {
                    list.Add(projectCode);
                }
            }

            return list;
        }


        private async Task<List<string>> GetEquipmentStations()
        {
            var list = new List<string>();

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
                string station = reader["StationCode"]?.ToString() ?? "";

                if (!string.IsNullOrWhiteSpace(station))
                {
                    list.Add(station);
                }
            }

            return list;
        }

        private async Task<List<UserDropdownItem>> GetDriEngineers()
        {
            var list = new List<UserDropdownItem>();

            string connectionString = GetConnectionString();

            try
            {
                using SqlConnection connection =
                    new SqlConnection(connectionString);

                const string query = @"
            SELECT
                EmployeeId,
                FullName,
                AssignedRole
            FROM dbo.SystemUsers
            WHERE IsActive = 1
              AND EmployeeId IS NOT NULL
              AND FullName IS NOT NULL
              AND EmployeeId NOT IN ('123456', '2063870', '2063905')
            ORDER BY FullName;";

                using SqlCommand command =
                    new SqlCommand(query, connection);

                await connection.OpenAsync();

                using SqlDataReader reader =
                    await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    list.Add(new UserDropdownItem
                    {
                        EmployeeId = reader["EmployeeId"]?.ToString() ?? "",
                        FullName = reader["FullName"]?.ToString() ?? "",
                        Role = reader["AssignedRole"]?.ToString() ?? ""
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "GetDriEngineers error: " + ex.Message);
            }

            return list;
        }

        private Task<List<string>> GetLineTargets()
        {
            var list = new List<string> { "Line-01", "Line-02", "Line-03" };
            return Task.FromResult(list);
        }


        private async Task<DailyConsumptionItem?> GetConsumptionById(int id)
        {
            string connectionString = GetConnectionString();
            try
            {
                using SqlConnection connection = new SqlConnection(connectionString);
                using SqlCommand command = new SqlCommand(
                    "SELECT * FROM DailyConsumption WHERE Id = @Id AND IsActive = 1", connection);
                command.Parameters.AddWithValue("@Id", id);
                await connection.OpenAsync();

                using SqlDataReader reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                    return MapConsumption(reader);
            }
            catch { }
            return null;
        }


        private async Task ReloadViewModelData(DailyConsumptionViewModel model)
        {
            model.CurrentPage = 1;
            model.PageSize = 15;

            var (records, totalRecords) = await GetDailyConsumptions(1, 15, null);
            model.Consumptions = records;
            model.TotalRecords = totalRecords;
            model.AvailableDates = await GetDistinctConsumptionDates();
            model.ProjectCodes = await GetProjectCodes();
            model.EquipmentStations = await GetEquipmentStations();
            model.DriEngineers = await GetDriEngineers();
            model.LineTargets = await GetLineTargets();
            ViewBag.AssetTargets = await GetMasterConnectorDescriptions();
        }


        private async Task<(List<DailyConsumptionItem> Records, int TotalRecords)>
            GetDailyConsumptions(int pageNumber, int pageSize, string? filterDate = null)
        {
            var list = new List<DailyConsumptionItem>();
            int totalRecords = 0;

            string connectionString = GetConnectionString();
            using SqlConnection connection = new SqlConnection(connectionString);

            // SP accepts only @PageNumber, @PageSize, @TotalRecords
            using SqlCommand command = new SqlCommand("dbo.GetDailyConsumptionReport", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@PageNumber", SqlDbType.Int).Value = pageNumber;
            command.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;

            SqlParameter totalParam = command.Parameters.Add("@TotalRecords", SqlDbType.Int);
            totalParam.Direction = ParameterDirection.Output;

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                list.Add(MapConsumption(reader));

            await reader.CloseAsync();

            if (totalParam.Value != DBNull.Value)
                totalRecords = Convert.ToInt32(totalParam.Value);

            // Client-side filter (SP doesn't support @FilterDate yet)
            if (!string.IsNullOrEmpty(filterDate) && DateTime.TryParse(filterDate, out DateTime filterDt))
            {
                list = list.Where(x => x.ConsumptionDate.Date == filterDt.Date).ToList();
                totalRecords = list.Count;
            }

            return (list, totalRecords);
        }


        private DailyConsumptionItem MapConsumption(SqlDataReader reader)
        {
            decimal? unitCostINR = reader["UnitCostINR"] == DBNull.Value
                ? null
                : Convert.ToDecimal(reader["UnitCostINR"]);

            decimal? totalCostINR = reader["TotalCostINR"] == DBNull.Value
                ? (unitCostINR.HasValue
                    ? unitCostINR.Value * Convert.ToInt32(reader["QuantityUsed"])
                    : null)
                : Convert.ToDecimal(reader["TotalCostINR"]);

            return new DailyConsumptionItem
            {
                Id = Convert.ToInt32(reader["Id"]),
                ConsumptionDate = Convert.ToDateTime(reader["ConsumptionDate"]),
                WorkingShift = reader["WorkingShift"]?.ToString() ?? "",
                ProjectCode = reader["ProjectCode"]?.ToString() ?? "",
                SpareDetails = reader["SpareDetails"]?.ToString() ?? "",
                Brand = reader["Brand"] == DBNull.Value
    ? null
    : reader["Brand"]?.ToString(),

                PartNumber = reader["PartNumber"] == DBNull.Value
    ? null
    : reader["PartNumber"]?.ToString(),
                EquipmentStation = reader["EquipmentStation"]?.ToString() ?? "",
                QuantityUsed = Convert.ToInt32(reader["QuantityUsed"]),
                LineTarget = reader["LineTarget"]?.ToString() ?? "",
                DriEngineer = reader["DriEngineer"]?.ToString() ?? "",
                UnitCostINR = unitCostINR,
                UnitCostCNY = reader["UnitCostCNY"] == DBNull.Value
                ? null
                : Convert.ToDecimal(reader["UnitCostCNY"]),

                TotalCostINR = totalCostINR,

                TotalCostCNY = reader["TotalCostCNY"] == DBNull.Value
                    ? null
                    : Convert.ToDecimal(reader["TotalCostCNY"]),
                IsActive = reader["IsActive"] == DBNull.Value
                    ? true
                    : Convert.ToBoolean(reader["IsActive"]),
                CreatedBy = reader["CreatedBy"] == DBNull.Value
                    ? null : reader["CreatedBy"].ToString(),
                CreatedDate = reader["CreatedDate"] == DBNull.Value
                    ? DateTime.MinValue : Convert.ToDateTime(reader["CreatedDate"]),
                ModifiedBy = reader["ModifiedBy"] == DBNull.Value
                    ? null : reader["ModifiedBy"].ToString(),
                ModifiedDate = reader["ModifiedDate"] == DBNull.Value
                    ? null : Convert.ToDateTime(reader["ModifiedDate"])
            };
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
    }
}