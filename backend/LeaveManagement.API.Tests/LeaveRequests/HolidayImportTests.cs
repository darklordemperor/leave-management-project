using System.Net;
using System.Text;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class HolidayImportTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task Importing_the_same_year_again_only_adds_what_is_missing()
    {
        var admin = await factory.HrAdminClientAsync();

        var first = await (await ImportAsync(admin, "2028.csv", "date,name\r\n2028-04-13,สงกรานต์\r\n")).DataAsync();
        var second = await (await ImportAsync(admin, "2028.CSV", "2028-04-13,Songkran\n2028-04-14,Songkran\n")).DataAsync();

        Assert.Equal((1, 0), (first.GetProperty("added").GetInt32(), first.GetProperty("skipped").GetInt32()));
        Assert.Equal((1, 1), (second.GetProperty("added").GetInt32(), second.GetProperty("skipped").GetInt32()));
        var saved = await (await admin.GetAsync("/api/public-holidays?from=2028-04-01&to=2028-04-30")).DataAsync();
        Assert.Equal(["สงกรานต์", "Songkran"], saved.EnumerateArray().Select(h => h.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task A_wrong_line_adds_nothing_and_only_HR_may_import()
    {
        var admin = await factory.HrAdminClientAsync();

        var wrong = await ImportAsync(admin, "a.csv", "2029-01-01,New Year\n01/05/2029,Labour Day\n");

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal("INVALID_HOLIDAY_FILE", await wrong.ErrorCodeAsync());
        Assert.Equal(0, (await (await admin.GetAsync("/api/public-holidays?from=2029-01-01")).DataAsync()).GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await ImportAsync(admin, "a.xlsx", "2029-01-01,New Year")).StatusCode);
        var manager = factory.ClientFor(await factory.AddManagerAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await ImportAsync(manager, "a.csv", "2029-01-01,New Year")).StatusCode);
    }

    [Theory]
    [InlineData("\uFEFFDate;Name\n2027-05-01;\"Labour \"\"Day\"\", national\"", "2027-05-01 Labour \"Day\", national")]
    [InlineData("2027-05-01,First\n\n2027-05-01,Second", "2027-05-01 First")]
    [InlineData("2027-05-01", "Line 1: the name is missing or longer than 150 characters.")]
    [InlineData("date,name\n2570-04-13,สงกรานต์", "Line 2: the date must look like YYYY-MM-DD and be between 2000 and 2100.")]
    [InlineData("date,name\n", "The file has no holidays.")]
    public void Reads_tables(string text, string expected)
    {
        Assert.Equal(expected, Describe(text, isCalendar: false));
    }

    [Theory]
    [InlineData("DTSTART;VALUE=DATE:20270413\r\nDTEND;VALUE=DATE:20270415\r\nSUMMARY;LANGUAGE=en:Song\r\n kran\\, day", "2027-04-13 Songkran, day|2027-04-14 Songkran, day")]
    [InlineData("DTSTART:20270501T000000Z\r\nDTEND:20270501T235900Z\r\nSUMMARY:Labour Day", "2027-05-01 Labour Day")]
    [InlineData("DTSTART;VALUE=DATE:20270501\r\nSUMMARY:Off\r\nSTATUS:CANCELLED", "The file has no holidays.")]
    [InlineData("DTSTART;VALUE=DATE:20270501\r\nRRULE:FREQ=YEARLY\r\nSUMMARY:Off", "Line 4: repeating events are not supported.")]
    [InlineData("SUMMARY:No date", "Line 4: the date must look like YYYY-MM-DD and be between 2000 and 2100.")]
    public void Reads_calendars(string text, string expected)
    {
        Assert.Equal(expected, Describe($"BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\n{text}\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n", isCalendar: true));
    }

    [Fact]
    public void Refuses_another_encoding_and_an_event_of_a_century()
    {
        Assert.Equal("Save the file as UTF-8 and try again.", HolidayFile.Read([0xCA, 0xA7, 0xA1], isCalendar: false).Error);
        Assert.Equal(
            "The file has more than 1000 holidays.",
            Describe("BEGIN:VEVENT\nDTSTART:20000101\nDTEND:21000101\nSUMMARY:x\nEND:VEVENT", isCalendar: true));
    }

    private static string Describe(string text, bool isCalendar)
    {
        var (holidays, error) = HolidayFile.Read(Encoding.UTF8.GetBytes(text), isCalendar);
        return error ?? string.Join('|', holidays.Select(holiday => $"{holiday.Date:yyyy-MM-dd} {holiday.Name}"));
    }

    private static Task<HttpResponseMessage> ImportAsync(HttpClient client, string fileName, string text)
    {
        return client.PostAsync(
            "/api/public-holidays/import",
            new MultipartFormDataContent { { new StringContent(text, Encoding.UTF8), "file", fileName } });
    }
}
