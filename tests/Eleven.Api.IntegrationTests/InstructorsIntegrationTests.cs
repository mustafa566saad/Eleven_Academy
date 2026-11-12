using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class InstructorsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateJwt(string role, IEnumerable<string>? permissions = null)
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, $"{role.ToLowerInvariant()}@eleven.academy"),
            new(ClaimTypes.Role, role)
        };

        if (permissions is not null)
        {
            claims.AddRange(permissions.Select(p => new Claim("permission", p)));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<List<AdminInstructorDto>> GetAllAdminInstructorsAsync(string adminToken)
    {
        var all = new List<AdminInstructorDto>();
        var page = 1;
        while (true)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/instructors?page={page}&pageSize=100");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var res = await _client.SendAsync(req);
            res.StatusCode.Should().Be(HttpStatusCode.OK);
            var paged = await res.Content.ReadFromJsonAsync<PagedResult<AdminInstructorDto>>();
            all.AddRange(paged!.Items);

            if (all.Count >= paged.TotalCount || paged.Items.Count == 0)
            {
                break;
            }

            page++;
        }
        return all;
    }

    private async Task<List<InstructorDto>> GetAllPublicInstructorsAsync(string? lang = null)
    {
        var all = new List<InstructorDto>();
        var page = 1;
        while (true)
        {
            var url = string.IsNullOrEmpty(lang)
                ? $"/api/v1/instructors?page={page}&pageSize=100"
                : $"/api/v1/instructors?lang={lang}&page={page}&pageSize=100";

            var res = await _client.GetAsync(url);
            res.StatusCode.Should().Be(HttpStatusCode.OK);
            var paged = await res.Content.ReadFromJsonAsync<PagedResult<InstructorDto>>();
            all.AddRange(paged!.Items);

            if (all.Count >= paged.TotalCount || paged.Items.Count == 0)
            {
                break;
            }

            page++;
        }
        return all;
    }

    [Fact]
    public async Task AdminInstructors_WithoutAuthentication_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/v1/admin/instructors");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminInstructors_StudentUser_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/instructors");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminInstructors_Crud_CreatesRetrievesUpdatesAndDeletesInstructor()
    {
        var adminToken = GenerateJwt(Roles.Admin, [
            Permissions.InstructorsRead,
            Permissions.InstructorsWrite,
            Permissions.InstructorsDelete
        ]);

        // 1. Create Instructor
        var createPayload = new CreateInstructorRequest(
            UserId: null,
            DisplayOrder: 1,
            IsActive: true,
            Translations:
            [
                new InstructorTranslationDto("ar", "د. أحمد كمال", "أستاذ الرياضيات المتقدمة", "رياضيات"),
                new InstructorTranslationDto("en", "Dr. Ahmed Kamal", "Senior Math Instructor", "Mathematics")
            ]);

        var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(createPayload)
        };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createRes = await _client.SendAsync(createReq);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createRes.Content.ReadFromJsonAsync<AdminInstructorDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.DisplayOrder.Should().Be(1);
        created.IsActive.Should().BeTrue();
        created.Translations.Should().HaveCount(2);

        var instructorId = created.Id;

        // 2. Get By ID
        var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/instructors/{instructorId}");
        getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var getRes = await _client.SendAsync(getReq);
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<AdminInstructorDto>();
        fetched!.Id.Should().Be(instructorId);

        // 3. Update Instructor
        var updatePayload = new UpdateInstructorRequest(
            UserId: null,
            DisplayOrder: 5,
            IsActive: false,
            Translations:
            [
                new InstructorTranslationDto("ar", "د. أحمد كمال المعدل", "سيرة محدثة", "فيزياء"),
                new InstructorTranslationDto("en", "Dr. Ahmed Kamal Updated", "Updated Bio", "Physics")
            ]);

        var updateReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/instructors/{instructorId}")
        {
            Content = JsonContent.Create(updatePayload)
        };
        updateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var updateRes = await _client.SendAsync(updateReq);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<AdminInstructorDto>();
        updated!.DisplayOrder.Should().Be(5);
        updated.IsActive.Should().BeFalse();
        updated.Translations.First(t => t.LanguageCode == "ar").Name.Should().Be("د. أحمد كمال المعدل");

        // 4. Delete Instructor
        var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/instructors/{instructorId}");
        deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var deleteRes = await _client.SendAsync(deleteReq);
        deleteRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. Subsequent GET returns 404
        var verifyGetReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/instructors/{instructorId}");
        verifyGetReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var verifyGetRes = await _client.SendAsync(verifyGetReq);
        verifyGetRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Instructors_Public_LanguageSwitchingAndFallback()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.InstructorsWrite]);

        // Instructor with both AR and EN
        var inst1Payload = new CreateInstructorRequest(
            UserId: null,
            DisplayOrder: 1,
            IsActive: true,
            Translations:
            [
                new InstructorTranslationDto("ar", "سامي يوسف", "سيرة عربية", "كيمياء"),
                new InstructorTranslationDto("en", "Sami Youssef", "English Bio", "Chemistry")
            ]);
        var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(inst1Payload)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res1 = await _client.SendAsync(req1);
        res1.StatusCode.Should().Be(HttpStatusCode.Created);
        var inst1 = await res1.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // Instructor with AR only (no English provided)
        var inst2Payload = new CreateInstructorRequest(
            UserId: null,
            DisplayOrder: 2,
            IsActive: true,
            Translations:
            [
                new InstructorTranslationDto("ar", "منى الشاذلي", "سيرة باللغة العربية فقط", "أحياء")
            ]);
        var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(inst2Payload)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res2 = await _client.SendAsync(req2);
        res2.StatusCode.Should().Be(HttpStatusCode.Created);
        var inst2 = await res2.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // Public Request with lang=en
        var enItems = await GetAllPublicInstructorsAsync("en");
        var publicInst1En = enItems.FirstOrDefault(i => i.Id == inst1!.Id);
        publicInst1En.Should().NotBeNull();
        publicInst1En!.Name.Should().Be("Sami Youssef");

        var publicInst2En = enItems.FirstOrDefault(i => i.Id == inst2!.Id);
        publicInst2En.Should().NotBeNull();
        publicInst2En!.Name.Should().Be("منى الشاذلي"); // Fallback to Arabic!

        // Public Request with lang=ar
        var arItems = await GetAllPublicInstructorsAsync("ar");
        var publicInst1Ar = arItems.FirstOrDefault(i => i.Id == inst1!.Id);
        publicInst1Ar.Should().NotBeNull();
        publicInst1Ar!.Name.Should().Be("سامي يوسف");
    }

    [Fact]
    public async Task Instructors_Public_OnlyActiveInstructorsReturned()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.InstructorsWrite]);

        // Create Active
        var activeReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(new CreateInstructorRequest(
                null, 1, true,
                [new InstructorTranslationDto("ar", "نشط", "سيرة", "تخصص")]))
        };
        activeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var activeRes = await _client.SendAsync(activeReq);
        var activeDto = await activeRes.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // Create Inactive
        var inactiveReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(new CreateInstructorRequest(
                null, 2, false,
                [new InstructorTranslationDto("ar", "غير نشط", "سيرة", "تخصص")]))
        };
        inactiveReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var inactiveRes = await _client.SendAsync(inactiveReq);
        var inactiveDto = await inactiveRes.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // Public list
        var publicItems = await GetAllPublicInstructorsAsync();
        publicItems.Should().Contain(i => i.Id == activeDto!.Id);
        publicItems.Should().NotContain(i => i.Id == inactiveDto!.Id);
    }

    [Fact]
    public async Task Instructors_Reorder_ChangesPublicOrder()
    {
        var adminToken = GenerateJwt(Roles.Admin, [
            Permissions.InstructorsRead,
            Permissions.InstructorsWrite
        ]);

        // Create two instructors
        var reqA = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(new CreateInstructorRequest(
                null, 1, true,
                [new InstructorTranslationDto("ar", "مدرس أ", "سيرة", "تخصص")]))
        };
        reqA.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var resA = await _client.SendAsync(reqA);
        var itemA = await resA.Content.ReadFromJsonAsync<AdminInstructorDto>();

        var reqB = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(new CreateInstructorRequest(
                null, 2, true,
                [new InstructorTranslationDto("ar", "مدرس ب", "سيرة", "تخصص")]))
        };
        reqB.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var resB = await _client.SendAsync(reqB);
        var itemB = await resB.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // Fetch all current admin instructors across all pages to pass the exact set.
        // A retry loop guards against concurrent tests inserting/deleting instructors against the shared database.
        HttpResponseMessage reorderRes = null!;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var allAdmin = await GetAllAdminInstructorsAsync(adminToken);

            // Put item B first, then item A, followed by any remaining items
            var orderedIds = new List<Guid> { itemB!.Id, itemA!.Id };
            orderedIds.AddRange(allAdmin.Select(x => x.Id).Where(id => id != itemA.Id && id != itemB.Id));

            var reorderReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/admin/instructors/reorder")
            {
                Content = JsonContent.Create(new ReorderInstructorsRequest(orderedIds))
            };
            reorderReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            reorderRes = await _client.SendAsync(reorderReq);

            if (reorderRes.StatusCode == HttpStatusCode.OK)
            {
                break;
            }

            await Task.Delay(200);
        }

        var errorBody = await reorderRes.Content.ReadAsStringAsync();
        reorderRes.StatusCode.Should().Be(HttpStatusCode.OK, because: errorBody);

        // Verify public endpoint respects new order
        var publicItems = await GetAllPublicInstructorsAsync();

        var indexB = publicItems.FindIndex(i => i.Id == itemB!.Id);
        var indexA = publicItems.FindIndex(i => i.Id == itemA!.Id);

        indexB.Should().BeGreaterThanOrEqualTo(0);
        indexA.Should().BeGreaterThanOrEqualTo(0);
        indexB.Should().BeLessThan(indexA);
    }

    [Fact]
    public async Task Instructors_PhotoUpload_ThenAnonymousRetrieval()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.InstructorsWrite]);

        // Create instructor
        var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(new CreateInstructorRequest(
                null, 1, true,
                [new InstructorTranslationDto("ar", "أستاذ صور", "سيرة", "تخصص")]))
        };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var createRes = await _client.SendAsync(createReq);
        var instructor = await createRes.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // Upload valid PNG image
        using var multipart = new MultipartFormDataContent();
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
        var byteContent = new ByteArrayContent(pngBytes);
        byteContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        multipart.Add(byteContent, "file", "avatar.png");

        var uploadReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/instructors/{instructor!.Id}/photo")
        {
            Content = multipart
        };
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var uploadRes = await _client.SendAsync(uploadReq);
        uploadRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await uploadRes.Content.ReadFromJsonAsync<AdminInstructorDto>();
        updated!.PhotoKey.Should().NotBeNullOrWhiteSpace();
        updated.PhotoKey.Should().StartWith("public/instructors/");
        updated.PhotoUrl.Should().Be($"/api/v1/files/{updated.PhotoKey}");

        // Anonymous retrieval of photo via /api/v1/files/{key}
        var getFileRes = await _client.GetAsync(updated.PhotoUrl);
        getFileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        getFileRes.Content.Headers.ContentType?.MediaType.Should().Be("image/png");
    }

    [Fact]
    public async Task Instructors_PhotoUpload_SvgAndNonImage_Rejected()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.InstructorsWrite]);

        // Create instructor
        var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(new CreateInstructorRequest(
                null, 1, true,
                [new InstructorTranslationDto("ar", "أستاذ فحص", "سيرة", "تخصص")]))
        };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var createRes = await _client.SendAsync(createReq);
        var instructor = await createRes.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // 1. Try uploading SVG
        using (var svgMultipart = new MultipartFormDataContent())
        {
            var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><circle r='10'/></svg>");
            var svgContent = new ByteArrayContent(svgBytes);
            svgContent.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");
            svgMultipart.Add(svgContent, "file", "malicious.svg");

            var svgReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/instructors/{instructor!.Id}/photo")
            {
                Content = svgMultipart
            };
            svgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var svgRes = await _client.SendAsync(svgReq);
            svgRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // 2. Try uploading non-image (plain text disguised as jpg extension)
        using (var fakeJpgMultipart = new MultipartFormDataContent())
        {
            var fakeBytes = Encoding.UTF8.GetBytes("Not a real jpeg image header content");
            var fakeContent = new ByteArrayContent(fakeBytes);
            fakeContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            fakeJpgMultipart.Add(fakeContent, "file", "fake.jpg");

            var fakeReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/instructors/{instructor!.Id}/photo")
            {
                Content = fakeJpgMultipart
            };
            fakeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var fakeRes = await _client.SendAsync(fakeReq);
            fakeRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task Instructors_PhotoUpload_Replace_DeletesOldFile()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.InstructorsWrite]);

        // Create instructor
        var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(new CreateInstructorRequest(
                null, 1, true,
                [new InstructorTranslationDto("ar", "أستاذ استبدال", "سيرة", "تخصص")]))
        };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var createRes = await _client.SendAsync(createReq);
        var instructor = await createRes.Content.ReadFromJsonAsync<AdminInstructorDto>();

        // 1. Upload Photo 1 (PNG)
        using var multipart1 = new MultipartFormDataContent();
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
        var byteContent1 = new ByteArrayContent(pngBytes);
        byteContent1.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        multipart1.Add(byteContent1, "file", "first.png");

        var uploadReq1 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/instructors/{instructor!.Id}/photo")
        {
            Content = multipart1
        };
        uploadReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var uploadRes1 = await _client.SendAsync(uploadReq1);
        uploadRes1.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto1 = await uploadRes1.Content.ReadFromJsonAsync<AdminInstructorDto>();
        var oldKey = dto1!.PhotoKey;

        // Verify photo 1 exists
        var checkOldRes = await _client.GetAsync($"/api/v1/files/{oldKey}");
        checkOldRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Upload Photo 2 (JPEG) - replaces Photo 1
        using var multipart2 = new MultipartFormDataContent();
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46 };
        var byteContent2 = new ByteArrayContent(jpegBytes);
        byteContent2.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        multipart2.Add(byteContent2, "file", "second.jpg");

        var uploadReq2 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/instructors/{instructor.Id}/photo")
        {
            Content = multipart2
        };
        uploadReq2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var uploadRes2 = await _client.SendAsync(uploadReq2);
        uploadRes2.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto2 = await uploadRes2.Content.ReadFromJsonAsync<AdminInstructorDto>();
        var newKey = dto2!.PhotoKey;

        newKey.Should().NotBe(oldKey);

        // Verify photo 2 exists
        var checkNewRes = await _client.GetAsync($"/api/v1/files/{newKey}");
        checkNewRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Verify old photo 1 is gone (deleted on replace)
        var checkOldAgainRes = await _client.GetAsync($"/api/v1/files/{oldKey}");
        checkOldAgainRes.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 3. Delete Photo
        var deletePhotoReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/instructors/{instructor.Id}/photo");
        deletePhotoReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deletePhotoRes = await _client.SendAsync(deletePhotoReq);
        deletePhotoRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Verify photo 2 is also deleted
        var checkNewAgainRes = await _client.GetAsync($"/api/v1/files/{newKey}");
        checkNewAgainRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
