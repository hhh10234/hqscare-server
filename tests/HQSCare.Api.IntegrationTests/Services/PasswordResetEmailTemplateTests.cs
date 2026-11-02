using HQSCare.Infrastructure.Services;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Services;

[TestFixture]
public class PasswordResetEmailTemplateTests
{
    private const string _sampleCode = "849201";

    [Test]
    public void RenderHtml_WhenGivenCode_ContainsCodeAndGreen800Color()
    {
        var html = PasswordResetEmailTemplate.RenderHtml(_sampleCode);

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain(_sampleCode));
            Assert.That(html, Does.Contain("#166534"));
            Assert.That(html, Does.Contain("HQSCare"));
            Assert.That(html, Does.Contain("Password Reset Verification Code"));
            Assert.That(html, Does.Contain("This code is valid for 10 minutes."));
            Assert.That(html, Does.Contain("<table"));
            Assert.That(html, Does.Contain("role=\"presentation\""));
            Assert.That(html, Does.Contain("style="));
        });
    }

    [Test]
    public void RenderHtml_WhenCodeContainsHtmlCharacters_HtmlEncodesCode()
    {
        const string rawCode = "12<34&56>";
        var html = PasswordResetEmailTemplate.RenderHtml(rawCode);

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("12&lt;34&amp;56&gt;"));
            Assert.That(html, Does.Not.Contain(rawCode));
        });
    }

    [Test]
    public void RenderHtml_ShouldNotContainScriptTagsOrTailwindCdn()
    {
        var html = PasswordResetEmailTemplate.RenderHtml(_sampleCode);

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Not.Contain("<script"));
            Assert.That(html, Does.Not.Contain("cdn.tailwindcss.com"));
            Assert.That(html, Does.Not.Contain("javascript:"));
        });
    }

    [Test]
    public void RenderPlainText_WhenGivenCode_ContainsCodeAndExpirationNotice()
    {
        var plainText = PasswordResetEmailTemplate.RenderPlainText(_sampleCode);

        Assert.Multiple(() =>
        {
            Assert.That(plainText, Does.Contain(_sampleCode));
            Assert.That(plainText, Does.Contain("HQSCare"));
            Assert.That(plainText, Does.Contain("Password Reset Verification Code"));
            Assert.That(plainText, Does.Contain("This code is valid for 10 minutes."));
            Assert.That(plainText, Does.Contain("Never share this code with anyone."));
        });
    }
}
