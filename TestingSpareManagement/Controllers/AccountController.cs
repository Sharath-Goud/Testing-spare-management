using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TestingSpareManagement.Data;
using TestingSpareManagement.Models;
using TestingSpareManagement.ViewModels;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace TestingSpareManagement.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AccountController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            string employeeId = model.EmployeeId.Trim();

            string employeeName = model.EmployeeName.Trim();

            // Check duplicate Employee ID
            bool employeeExists = await _context.Users
                .AnyAsync(x => x.EmployeeId == employeeId);

            if (employeeExists)
            {
                ModelState.AddModelError(
                    nameof(model.EmployeeId),
                    "This Employee ID is already registered."
                );

                return View(model);
            }

            // Create user
            var user = new User
            {
                EmployeeId = employeeId,
                EmployeeName = employeeName,
                Password = model.Password,
                CreatedDate = DateTime.Now,
                IsActive = true
            };

            _context.Users.Add(user);

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] =
                "Registration successful. Please login.";

            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult Login()
        {
            return View();
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            string employeeId = model.EmployeeId.Trim();
            string password = model.Password;

            var connection = _context.Database.GetDbConnection();

            bool closeConnection =
                connection.State != System.Data.ConnectionState.Open;

            try
            {
                if (closeConnection)
                {
                    await connection.OpenAsync();
                }

                await using var command = connection.CreateCommand();

                command.CommandText = @"
            SELECT TOP (1)
                Id,
                EmployeeId,
                FullName,
                PasswordHash,
                [Role]
            FROM dbo.SystemUsers
            WHERE EmployeeId = @EmployeeId
              AND IsActive = 1;";

                var parameter = command.CreateParameter();
                parameter.ParameterName = "@EmployeeId";
                parameter.Value = employeeId;
                parameter.DbType = System.Data.DbType.String;
                parameter.Size = 50;

                command.Parameters.Add(parameter);

                int userId;
                string dbEmployeeId;
                string employeeName;
                string storedPassword;
                string role;

                await using (var reader = await command.ExecuteReaderAsync())
                {
                    if (!await reader.ReadAsync())
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            "Invalid Employee ID or Password.");

                        return View(model);
                    }

                    userId = Convert.ToInt32(reader["Id"]);
                    dbEmployeeId = reader["EmployeeId"].ToString() ?? "";
                    employeeName = reader["FullName"].ToString() ?? "";
                    storedPassword = reader["PasswordHash"].ToString() ?? "";

                    role = reader["Role"] == DBNull.Value
                        ? ""
                        : reader["Role"].ToString()?.Trim() ?? "";

                    role = role.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                        ? "Admin"
                        : role.Equals("Employee", StringComparison.OrdinalIgnoreCase)
                            ? "Employee"
                            : "";
                }

                // PASSWORD VALIDATION
                if (!string.Equals(
                    password,
                    storedPassword,
                    StringComparison.Ordinal))
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Invalid Employee ID or Password.");

                    return View(model);
                }

                // ROLE VALIDATION
                if (role != "Admin" && role != "Employee")
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Your account does not have a valid role. Please contact the administrator.");

                    return View(model);
                }

                // CLEAR PREVIOUS LOGIN
                await HttpContext.SignOutAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme);

                HttpContext.Session.Clear();

                // SAVE SESSION DETAILS
                HttpContext.Session.SetInt32("UserId", userId);
                HttpContext.Session.SetString("EmployeeId", dbEmployeeId);
                HttpContext.Session.SetString("EmployeeName", employeeName);
                HttpContext.Session.SetString("Role", role);

                // CREATE AUTHENTICATION CLAIMS
                var claims = new List<Claim>
                {
                    new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                    new Claim(ClaimTypes.Name, dbEmployeeId),
                    new Claim(ClaimTypes.Role, role)
                };

                var identity = new ClaimsIdentity(
                    claims,
                    CookieAuthenticationDefaults.AuthenticationScheme);

                var principal = new ClaimsPrincipal(identity);

                // CREATE AUTHENTICATION COOKIE
                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    principal,
                    new AuthenticationProperties
                    {
                        IsPersistent = true,
                        AllowRefresh = true
                    });

                // REDIRECT TO DASHBOARD
                return RedirectToAction("Index", "Dashboard");
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Unable to process login right now. Please try again.");

                return View(model);
            }
            finally
            {
                if (closeConnection &&
                    connection.State == System.Data.ConnectionState.Open)
                {
                    await connection.CloseAsync();
                }
            }
        }


        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            string employeeId = model.EmployeeId.Trim();

            var connection = _context.Database.GetDbConnection();

            bool closeConnection =
                connection.State != System.Data.ConnectionState.Open;

            try
            {
                if (closeConnection)
                {
                    await connection.OpenAsync();
                }

                // Check whether Employee ID exists
                await using var checkCommand = connection.CreateCommand();

                checkCommand.CommandText = @"
            SELECT COUNT(1)
            FROM dbo.SystemUsers
            WHERE EmployeeId = @EmployeeId
              AND IsActive = 1;";

                var employeeParameter = checkCommand.CreateParameter();
                employeeParameter.ParameterName = "@EmployeeId";
                employeeParameter.Value = employeeId;
                employeeParameter.DbType = System.Data.DbType.String;
                employeeParameter.Size = 50;

                checkCommand.Parameters.Add(employeeParameter);

                int employeeExists =
                    Convert.ToInt32(await checkCommand.ExecuteScalarAsync());

                if (employeeExists == 0)
                {
                    ModelState.AddModelError(
                        nameof(model.EmployeeId),
                        "Employee ID does not exist.");

                    return View(model);
                }

                // Update password
                await using var updateCommand = connection.CreateCommand();

                updateCommand.CommandText = @"
            UPDATE dbo.SystemUsers
            SET PasswordHash = @PasswordHash,
                ModifiedDate = GETDATE()
            WHERE EmployeeId = @EmployeeId
              AND IsActive = 1;";

                var passwordParameter = updateCommand.CreateParameter();
                passwordParameter.ParameterName = "@PasswordHash";
                passwordParameter.Value = model.NewPassword;
                passwordParameter.DbType = System.Data.DbType.String;
                passwordParameter.Size = 255;

                updateCommand.Parameters.Add(passwordParameter);

                var updateEmployeeParameter = updateCommand.CreateParameter();
                updateEmployeeParameter.ParameterName = "@EmployeeId";
                updateEmployeeParameter.Value = employeeId;
                updateEmployeeParameter.DbType = System.Data.DbType.String;
                updateEmployeeParameter.Size = 50;

                updateCommand.Parameters.Add(updateEmployeeParameter);

                int rowsAffected =
                    await updateCommand.ExecuteNonQueryAsync();

                if (rowsAffected > 0)
                {
                    TempData["SuccessMessage"] =
                        "Password changed successfully. Please login with your new password.";

                    return RedirectToAction(nameof(Login));
                }

                ModelState.AddModelError(
                    string.Empty,
                    "Unable to change the password. Please try again.");

                return View(model);
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Unable to process your request right now. Please try again.");

                return View(model);
            }
            finally
            {
                if (closeConnection &&
                    connection.State == System.Data.ConnectionState.Open)
                {
                    await connection.CloseAsync();
                }
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();

            return RedirectToAction(nameof(Login));
        }
    }
}