using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Tovi.Api.Data;
using Tovi.Domain;
using Xunit;

namespace Tovi.Tests;

public sealed partial class BehaviorTests
{
    [Fact]
    public async Task HourCodes_AdminGeneratesAndListsCodesForAPackage()
    {
        await User(UserType.Admin, "07742000001");
        var admin = Client(await Login("admin", "07742000001"));
        var package = await Json(await admin.PostAsJsonAsync("/api/admin/hour-packages", new
        {
            name = "باقة " + Guid.NewGuid().ToString("N")[..6], monthlyHoursLimit = 1, validityDays = 30, priceIqd = 0,
            reportLevel = "Basic", attendanceEnabled = true, exportEnabled = false, isActive = true
        }));
        var id = package.GetProperty("id").GetGuid();

        var made = await Json(await admin.PostAsJsonAsync($"/api/admin/hour-packages/{id}/codes", new { count = 3 }));
        Assert.Equal(3, made.GetProperty("codes").GetArrayLength());
        var listed = await Json(await admin.GetAsync($"/api/admin/hour-packages/{id}/codes"));
        Assert.Equal(3, listed.GetArrayLength());

        var tooMany = await admin.PostAsJsonAsync($"/api/admin/hour-packages/{id}/codes", new { count = 101 });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        var past = await admin.PostAsJsonAsync($"/api/admin/hour-packages/{id}/codes", new { count = 1, expiresAt = factory.Clock.UtcNow.AddDays(-1) });
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);
        var unknown = await admin.PostAsJsonAsync($"/api/admin/hour-packages/{Guid.NewGuid()}/codes", new { count = 1 });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        // A teacher can redeem a generated code.
        await User(UserType.Teacher, "07742000002");
        var teacher = Client(await Login("teacher", "07742000002"));
        var code = made.GetProperty("codes")[0].GetProperty("code").GetString();
        Assert.Equal(HttpStatusCode.OK, (await teacher.PostAsJsonAsync("/api/teacher/hour-packages/redeem", new { code })).StatusCode);
    }

    [Fact]
    public async Task Institute_LinksARegisteredTeacherAndTheyOpenARoomFromThePool()
    {
        var institute = await User(UserType.InstituteManager, "07742000011");
        var teacher = await User(UserType.Teacher, "07742000012");
        await User(UserType.Student, "07742000013");
        var client = Client(await Login("institute", "07742000011"));

        // A student's phone stays taken; a registered teacher is linked instead of rejected.
        var taken = await client.PostAsJsonAsync("/api/institute/teachers", new { firstName = "ا", lastName = "ب", phone = "07742000013", password = "Pass#12345" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        var linked = await Json(await client.PostAsJsonAsync("/api/institute/teachers", new { firstName = "ا", lastName = "ب", phone = "07742000012" }));
        Assert.True(linked.GetProperty("linked").GetBoolean());
        Assert.True(await Read(db => db.InstituteTeachers.AnyAsync(x => x.InstituteId == institute && x.TeacherId == teacher)));
        var again = await client.PostAsJsonAsync("/api/institute/teachers", new { firstName = "ا", lastName = "ب", phone = "07742000012" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // With an empty pool the room is still refused; with minutes it opens and the pool funds the session.
        var teacherClient = Client(await Login("teacher", "07742000012"));
        Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.PostAsJsonAsync("/api/teacher/classrooms", new { title = "قاعة" })).StatusCode);
        await Mutate(async db => (await db.HourPools.SingleAsync(p => p.InstituteId == institute)).RemainingMinutes = 120);
        var room = await Json(await teacherClient.PostAsJsonAsync("/api/teacher/classrooms", new { title = "قاعة المعهد" }));
        var session = await client.PostAsJsonAsync("/api/institute/sessions", new { classroomId = room.GetProperty("id").GetGuid(), startsAt = factory.Clock.UtcNow.AddDays(1), durationMinutes = 60 });
        Assert.Equal(HttpStatusCode.OK, session.StatusCode);
        Assert.Equal(60, await Read(db => db.HourPools.Where(p => p.InstituteId == institute).Select(p => p.RemainingMinutes).SingleAsync()));
    }
}

public sealed partial class BehaviorTests
{
    [Fact]
    public async Task Courses_TeacherReadsAndEditsACourseWithCatalog()
    {
        await User(UserType.Teacher, "07742000021");
        var client = Client(await Login("teacher", "07742000021"));
        var course = await Json(await client.PostAsJsonAsync("/api/teacher/courses", new { title = "دورة" }));
        var id = course.GetProperty("id").GetGuid();

        var catalogResponse = await client.GetAsync("/api/teacher/catalog");
        if (!catalogResponse.IsSuccessStatusCode) throw new Exception("CATALOG " + (int)catalogResponse.StatusCode + " " + await catalogResponse.Content.ReadAsStringAsync());
        var catalog = await Json(catalogResponse);
        Assert.Equal(System.Text.Json.JsonValueKind.Array, catalog.GetProperty("subjects").ValueKind);

        var edit = await client.PutAsJsonAsync($"/api/teacher/courses/{id}", new { title = "دورة محدّثة", description = "وصف الدورة" });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var read = await Json(await client.GetAsync($"/api/teacher/courses/{id}"));
        Assert.Equal("دورة محدّثة", read.GetProperty("title").GetString());
        Assert.Equal("وصف الدورة", read.GetProperty("description").GetString());
        Assert.Equal(0, read.GetProperty("lessons").GetInt32());

        var blank = await client.PutAsJsonAsync($"/api/teacher/courses/{id}", new { title = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);

        await User(UserType.Teacher, "07742000022");
        var other = Client(await Login("teacher", "07742000022"));
        Assert.NotEqual(HttpStatusCode.OK, (await other.PutAsJsonAsync($"/api/teacher/courses/{id}", new { title = "اختراق" })).StatusCode);
    }
}
