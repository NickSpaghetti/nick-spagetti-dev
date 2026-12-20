using Microsoft.Playwright;
using Xunit;

namespace NickSpaghetti.Web.E2ETests;

[Collection(E2ESuite.Name)]
[Trait("Suite", "E2E")]
public sealed class UserFlowE2ETests(ProdAppFixture fixture)
{
    [Fact]
    public async Task Flow1_PublicReader_ThemeWiiChannelsHtmxAndAbout()
    {
        (IBrowserContext context, IPage page) = await fixture.NewPublicPageAsync();
        await using IBrowserContext _ = context;

        int adminEditLinkRequests = 0;
        page.Request += (_, req) =>
        {
            if (req.Url.Contains("/admin/ui/edit-link", StringComparison.Ordinal))
            {
                adminEditLinkRequests++;
            }
        };

        await page.GotoAsync(fixture.BaseUrl);
        Assert.Equal("~/NickSpaghetti", (await page.Locator(".brand").TextContentAsync())?.Trim());

        // Toggle dark/light theme and verify persistence across reload
        string? initialTheme = await page.EvaluateAsync<string?>("() => document.documentElement.getAttribute('data-theme')");
        await page.Locator("[data-theme-toggle]").ClickAsync();
        string? toggledTheme = await page.EvaluateAsync<string?>("() => document.documentElement.getAttribute('data-theme')");
        Assert.NotEqual(initialTheme, toggledTheme);

        await page.ReloadAsync();
        string? persistedTheme = await page.EvaluateAsync<string?>("() => document.documentElement.getAttribute('data-theme')");
        Assert.Equal(toggledTheme, persistedTheme);

        // Click Project Wii Channel -> /projects/{slug}
        await page.Locator("a.wii-channel[href='/projects/nick-spagetti-dev']").ClickAsync();
        await page.WaitForURLAsync("**/projects/nick-spagetti-dev");
        Assert.Contains("nick-spagetti-dev", await page.Locator(".article-header h1").TextContentAsync(), StringComparison.Ordinal);
        Assert.Equal(0, await page.Locator(".article-edit-btn").CountAsync());

        // /devlogs HTMX category filter + search -> /posts/{slug}
        await page.GotoAsync($"{fixture.BaseUrl}/devlogs");
        await page.Locator("a.chip", new PageLocatorOptions { HasTextString = "homelab" }).ClickAsync();
        await page.WaitForSelectorAsync(".empty-state");
        await page.Locator("a.chip", new PageLocatorOptions { HasTextString = "all" }).ClickAsync();
        await page.WaitForSelectorAsync("a.wii-channel[href='/posts/hello-beastcoast']");

        await page.Locator("a.wii-channel[href='/posts/hello-beastcoast']").ClickAsync();
        await page.WaitForURLAsync("**/posts/hello-beastcoast");
        Assert.Contains("#dotnet", await page.Locator(".tag-row").TextContentAsync(), StringComparison.Ordinal);
        await page.WaitForSelectorAsync(".prose pre code .token.keyword");
        Assert.Equal(0, await page.Locator(".article-edit-btn").CountAsync());
        Assert.Equal(0, adminEditLinkRequests);

        // Forged ns_admin_ui cookie without valid admin auth must not show edit button and must self-clear
        await context.AddCookiesAsync([new Cookie { Name = "ns_admin_ui", Value = "1", Url = fixture.BaseUrl }]);
        await page.ReloadAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        Assert.Equal(0, await page.Locator(".article-edit-btn").CountAsync());
        string? remainingCookies = await page.EvaluateAsync<string>("() => document.cookie");
        Assert.DoesNotContain("ns_admin_ui=1", remainingCookies ?? string.Empty, StringComparison.Ordinal);

        // /about (verifies Prism is not loaded on pages without code blocks)
        await page.GotoAsync($"{fixture.BaseUrl}/about");
        Assert.Equal("About", (await page.Locator("h1").TextContentAsync())?.Trim());
        Assert.Equal(0, await page.Locator("script[src*='prism']").CountAsync());
    }

    [Fact]
    public async Task Flow2_AdminPostLifecycle_DraftEditPublishAndDeleteModal()
    {
        (IBrowserContext context, IPage page) = await fixture.NewAdminPageAsync();
        await using IBrowserContext _ = context;

        await page.GotoAsync($"{fixture.BaseUrl}/admin");
        ILocator postForm = page.Locator("form[action='/admin/posts']");
        Assert.True(await postForm.Locator("input[name='saveAsDraft']").IsCheckedAsync());

        // HTMX live Markdown preview (including Prism syntax highlighting on swapped HTML)
        await postForm.Locator("textarea[name='bodyMarkdown']").FillAsync("## E2E Preview Heading\n\n```csharp\npublic sealed class Demo {}\n```");
        await page.WaitForSelectorAsync("#markdown-preview h2");
        Assert.Equal("E2E Preview Heading", (await page.Locator("#markdown-preview h2").TextContentAsync())?.Trim());
        await page.WaitForSelectorAsync("#markdown-preview pre code .token.keyword");

        // Tag autocomplete (# prefix regression + invalid tag error + new tag creation)
        ILocator tagInput = postForm.Locator("[data-tag-input]");
        await tagInput.FocusAsync();
        await tagInput.FillAsync("#");
        await page.WaitForSelectorAsync(".tag-suggestion-item");
        Assert.Contains("#dotnet", await postForm.Locator("[data-tag-suggestions]").TextContentAsync(), StringComparison.Ordinal);

        await tagInput.FillAsync("bad tag");
        await tagInput.PressAsync("Enter");
        Assert.True(await postForm.Locator("[data-tag-error]").IsVisibleAsync());

        await tagInput.FillAsync("#playwright-tag");
        await tagInput.PressAsync("Enter");
        Assert.Contains("#playwright-tag", await postForm.Locator("[data-tag-chips]").TextContentAsync(), StringComparison.Ordinal);

        // Create as draft
        await postForm.Locator("input[name='slug']").FillAsync("e2e-draft-post");
        await postForm.Locator("input[name='title']").FillAsync("E2E Draft Post");
        await postForm.Locator("input[name='summary']").FillAsync("Created via Playwright E2E.");
        await page.RunAndWaitForResponseAsync(
            async () => await postForm.Locator("button[type='submit']", new LocatorLocatorOptions { HasTextString = "create post" }).ClickAsync(),
            r => r.Url.EndsWith("/admin/posts", StringComparison.Ordinal) && r.Request.Method == "POST");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Draft must be 404 publicly
        IResponse? draftPublic = await page.GotoAsync($"{fixture.BaseUrl}/posts/e2e-draft-post");
        Assert.Equal(404, draftPublic!.Status);

        // Edit post -> uncheck Save as draft -> save -> now 200 publicly with #playwright-tag
        await page.GotoAsync($"{fixture.BaseUrl}/admin?status=draft");
        await page.RunAndWaitForResponseAsync(
            async () => await page.Locator("tr", new PageLocatorOptions { HasTextString = "E2E Draft Post" }).Locator("a", new LocatorLocatorOptions { HasTextString = "edit" }).ClickAsync(),
            r => r.Url.EndsWith("/edit", StringComparison.Ordinal) && r.Request.Method == "GET");
        await page.WaitForSelectorAsync("button[type='submit']:has-text('save changes')");
        await page.Locator("input[name='saveAsDraft']").UncheckAsync();
        await page.Locator("input[name='title']").FillAsync("E2E Published Post");
        await page.RunAndWaitForResponseAsync(
            async () => await page.Locator("button[type='submit']", new PageLocatorOptions { HasTextString = "save changes" }).ClickAsync(),
            r => r.Url.EndsWith("/edit", StringComparison.Ordinal) && r.Request.Method == "POST");
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

        IResponse? publishedPublic = await page.GotoAsync($"{fixture.BaseUrl}/posts/e2e-draft-post");
        Assert.Equal(200, publishedPublic!.Status);
        Assert.Contains("#playwright-tag", await page.Locator(".tag-row").TextContentAsync(), StringComparison.Ordinal);

        // Logged-in admin sees top-right Edit button on published post and project pages
        await page.WaitForSelectorAsync(".article-edit-btn");
        await page.Locator(".article-edit-btn").ClickAsync();
        await page.WaitForURLAsync("**/admin/posts/*/edit");
        Assert.Equal("E2E Published Post", await page.Locator("input[name='title']").InputValueAsync());

        await page.GotoAsync($"{fixture.BaseUrl}/projects/nick-spagetti-dev");
        await page.WaitForSelectorAsync(".article-edit-btn");
        await page.Locator(".article-edit-btn").ClickAsync();
        await page.WaitForURLAsync("**/admin/projects/*/edit");
        Assert.Equal("nick-spagetti-dev", await page.Locator("input[name='name']").InputValueAsync());

        // Delete confirmation modal: disabled until exact title typed -> soft delete -> 404 publicly
        await page.GotoAsync($"{fixture.BaseUrl}/admin");
        await page.Locator("tr", new PageLocatorOptions { HasTextString = "E2E Published Post" }).Locator("button[data-delete-open]").ClickAsync();
        await page.WaitForSelectorAsync("#delete-modal[open]");

        ILocator confirmBtn = page.Locator("#delete-modal-submit");
        Assert.True(await confirmBtn.IsDisabledAsync());

        await page.Locator("#delete-modal-input").FillAsync("Wrong Title");
        Assert.True(await confirmBtn.IsDisabledAsync());

        await page.Locator("#delete-modal-input").FillAsync("E2E Published Post");
        Assert.False(await confirmBtn.IsDisabledAsync());

        await page.RunAndWaitForResponseAsync(
            async () => await confirmBtn.ClickAsync(),
            r => r.Url.EndsWith("/delete", StringComparison.Ordinal) && r.Request.Method == "POST");
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

        IResponse? afterDelete = await page.GotoAsync($"{fixture.BaseUrl}/posts/e2e-draft-post");
        Assert.Equal(404, afterDelete!.Status);
    }

    [Fact]
    public async Task Flow3_AdminTagManagement_CreateRenameAndDelete()
    {
        (IBrowserContext context, IPage page) = await fixture.NewAdminPageAsync();
        await using IBrowserContext _ = context;

        await page.GotoAsync($"{fixture.BaseUrl}/admin");
        await page.Locator("nav.admin-tabs a[href='/admin?tab=tags']").ClickAsync();
        await page.WaitForURLAsync("**/admin?tab=tags");

        // Create standard tag
        await page.Locator("form[action='/admin/tags'] input[name='name']").FillAsync("esp32");
        await page.Locator("form[action='/admin/tags'] button[type='submit']").ClickAsync();
        await page.WaitForURLAsync("**/admin?tab=tags");

        ILocator tagRow = page.Locator("tr", new PageLocatorOptions { HasTextString = "esp32" });
        await tagRow.Locator("input[name='name']").FillAsync("esp32-s3");
        await tagRow.Locator("button", new LocatorLocatorOptions { HasTextString = "save" }).ClickAsync();
        await page.WaitForURLAsync("**/admin?tab=tags");

        ILocator renamedRow = page.Locator("tr", new PageLocatorOptions { HasTextString = "esp32-s3" });
        Assert.Equal(1, await renamedRow.CountAsync());

        await renamedRow.Locator("button", new LocatorLocatorOptions { HasTextString = "delete" }).ClickAsync();
        await page.WaitForURLAsync("**/admin?tab=tags");
        Assert.Equal(0, await page.Locator("tr", new PageLocatorOptions { HasTextString = "esp32-s3" }).CountAsync());
    }
}
