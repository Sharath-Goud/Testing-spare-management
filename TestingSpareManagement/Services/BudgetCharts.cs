using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TestingSpareManagement.Models;

namespace TestingSpareManagement.Services
{
    // Builds the report charts as SVG text. No extra NuGet package is needed.
    public static class BudgetCharts
    {
        public static readonly string[] Palette =
        {
            "#3B4CCA", "#8B5CF6", "#DC2626", "#F59E0B", "#10B981", "#0EA5E9",
            "#EC4899", "#84CC16", "#F97316", "#14B8A6", "#6366F1", "#64748B"
        };

        private static string Inv(FormattableString text) => FormattableString.Invariant(text);

        private static string Text(double x, double y, string value, double size = 9,
            string anchor = "start", string color = "#475569", bool bold = false) =>
            Inv($"<text x='{x:0.##}' y='{y:0.##}' font-family='Lato, Arial' font-size='{size}' ") +
            $"text-anchor='{anchor}' fill='{color}' font-weight='{(bold ? "bold" : "normal")}'>{value}</text>";

        private static string Short(string month) => month.Length > 3 ? month.Substring(0, 3) : month;

        private static string Lakhs(decimal value) =>
            (value / 100000m).ToString("0.##", CultureInfo.InvariantCulture) + " L";

        // Budget vs actual expense, month by month (800 x 185)
        public static string Line(IReadOnlyList<MonthlyLedgerItem> data)
        {
            const double width = 800, height = 185, left = 52, right = 18, top = 30, bottom = 24;
            double plotW = width - left - right, plotH = height - top - bottom;

            decimal peak = data.Count == 0 ? 0 : data.Max(x => Math.Max(x.AllocatedBudgetINR, x.ActualExpensesINR));
            // Round the axis up to a clean step
            double raw = peak <= 0 ? 25000 : (double)peak / 4;
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double step = new[] { 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 }.First(m => m * magnitude >= raw) * magnitude;
            double max = step * 4;

            double X(int i) => left + plotW * (i + 0.5) / Math.Max(1, data.Count);
            double Y(decimal v) => top + plotH - plotH * (double)v / max;
            string Points(Func<MonthlyLedgerItem, decimal> pick) =>
                string.Join(" ", data.Select((d, i) => Inv($"{X(i):0.##},{Y(pick(d)):0.##}")));

            var svg = new StringBuilder();
            svg.Append(Inv($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='{height}' viewBox='0 0 {width} {height}'>"));
            svg.Append(Inv($"<rect x='0' y='0' width='{width}' height='{height}' fill='#FFFFFF'/>"));

            for (int i = 0; i <= 4; i++)
            {
                double y = top + plotH - plotH * i / 4;
                svg.Append(Inv($"<line x1='{left}' y1='{y:0.##}' x2='{width - right}' y2='{y:0.##}' stroke='#E2E8F0' stroke-width='1'/>"));
                svg.Append(Text(left - 7, y + 3, Lakhs((decimal)(step * i)), 9, "end"));
            }

            if (data.Count > 0)
            {
                svg.Append(Inv($"<polygon points='{X(0):0.##},{top + plotH} {Points(d => d.ActualExpensesINR)} {X(data.Count - 1):0.##},{top + plotH}' fill='#DC2626' fill-opacity='0.08'/>"));
                svg.Append($"<polyline points='{Points(d => d.AllocatedBudgetINR)}' fill='none' stroke='#6D28D9' stroke-width='2' stroke-dasharray='6,4'/>");
                svg.Append($"<polyline points='{Points(d => d.ActualExpensesINR)}' fill='none' stroke='#DC2626' stroke-width='2.4'/>");
            }

            for (int i = 0; i < data.Count; i++)
            {
                svg.Append(Inv($"<circle cx='{X(i):0.##}' cy='{Y(data[i].AllocatedBudgetINR):0.##}' r='2.6' fill='#6D28D9'/>"));
                svg.Append(Inv($"<circle cx='{X(i):0.##}' cy='{Y(data[i].ActualExpensesINR):0.##}' r='3.2' fill='#DC2626'/>"));
                svg.Append(Text(X(i), height - 8, Short(data[i].MonthName), 9, "middle"));
            }

            svg.Append("<line x1='300' y1='11' x2='326' y2='11' stroke='#6D28D9' stroke-width='2' stroke-dasharray='6,4'/>");
            svg.Append(Text(332, 14, "Allocated Budget"));
            svg.Append("<line x1='440' y1='11' x2='466' y2='11' stroke='#DC2626' stroke-width='2.4'/>");
            svg.Append(Text(472, 14, "Actual Expense"));
            return svg.Append("</svg>").ToString();
        }

        // Share of the year's expense per month, as a donut with legend (480 x 170)
        public static string Pie(IReadOnlyList<MonthlyLedgerItem> data)
        {
            const double cx = 90, cy = 85, outer = 76, inner = 44;
            decimal total = data.Sum(x => x.ActualExpensesINR);

            var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='480' height='170' viewBox='0 0 480 170'>");
            svg.Append("<rect x='0' y='0' width='480' height='170' fill='#FFFFFF'/>");

            if (total <= 0)
            {
                svg.Append(Text(240, 88, "No expenses recorded", 12, "middle"));
                return svg.Append("</svg>").ToString();
            }

            string Point(double r, double a) => Inv($"{cx + r * Math.Cos(a):0.###},{cy + r * Math.Sin(a):0.###}");
            double angle = -Math.PI / 2;

            for (int i = 0; i < data.Count; i++)
            {
                double share = (double)(data[i].ActualExpensesINR / total);
                double sweep = Math.Min(share * 2 * Math.PI, 2 * Math.PI - 0.0001);
                string color = Palette[(data[i].MonthNumber - 1 + 12) % 12];

                if (sweep > 0)
                {
                    int large = sweep > Math.PI ? 1 : 0;
                    double end = angle + sweep;
                    svg.Append($"<path d='M {Point(outer, angle)} A {outer},{outer} 0 {large} 1 {Point(outer, end)} " +
                               $"L {Point(inner, end)} A {inner},{inner} 0 {large} 0 {Point(inner, angle)} Z' " +
                               $"fill='{color}' stroke='#FFFFFF' stroke-width='1'/>");
                    angle = end;
                }

                // Legend: two columns of six months
                double x = 195 + (i / 6) * 143, y = 30 + (i % 6) * 23;
                svg.Append(Inv($"<rect x='{x}' y='{y - 8}' width='9' height='9' fill='{color}'/>"));
                svg.Append(Text(x + 14, y, Short(data[i].MonthName), 10, "start", "#0F172A", true));
                svg.Append(Text(x + 42, y, (share * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%", 10));
                svg.Append(Text(x + 82, y, Lakhs(data[i].ActualExpensesINR), 10));
            }

            svg.Append(Text(cx, cy - 2, Lakhs(total), 14, "middle", "#0F172A", true));
            svg.Append(Text(cx, cy + 12, "Total spent", 9, "middle"));
            return svg.Append("</svg>").ToString();
        }
    }
}