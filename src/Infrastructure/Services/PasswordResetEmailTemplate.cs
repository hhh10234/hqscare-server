using System.Net;

namespace HQSCare.Infrastructure.Services;

internal static class PasswordResetEmailTemplate
{
    public const string PrimaryColor = "#166534";
    public const string ValidityDurationText = "This code is valid for 10 minutes.";

    public static string RenderHtml(string code)
    {
        var encodedCode = WebUtility.HtmlEncode(code);

        return $"""
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>HQSCare Password Reset</title>
</head>
<body style="margin: 0; padding: 0; background-color: #f3f4f6; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; -webkit-font-smoothing: antialiased; color: #1f2937;">
  <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color: #f3f4f6; margin: 0; padding: 24px 0;">
    <tr>
      <td align="center">
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width: 600px; width: 100%; margin: 0 auto; background-color: #ffffff; border-radius: 8px; overflow: hidden; border: 1px solid #e5e7eb; box-shadow: 0 1px 3px 0 rgba(0, 0, 0, 0.1);">
          <!-- Header -->
          <tr>
            <td style="background-color: #166534; padding: 24px 32px; text-align: left;">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
                <tr>
                  <td>
                    <span style="color: #ffffff; font-size: 22px; font-weight: 700; letter-spacing: 0.5px; text-decoration: none;">HQSCare</span>
                  </td>
                </tr>
              </table>
            </td>
          </tr>

          <!-- Main Content -->
          <tr>
            <td style="padding: 32px 32px 24px 32px;">
              <h1 style="margin: 0 0 16px 0; font-size: 20px; font-weight: 600; color: #166534; line-height: 1.4;">
                Password Reset Verification Code
              </h1>
              <p style="margin: 0 0 20px 0; font-size: 15px; line-height: 1.6; color: #374151;">
                You recently requested to reset the password for your HQSCare account. Please use the verification code below to complete your request:
              </p>

              <!-- OTP Box -->
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin: 24px 0;">
                <tr>
                  <td align="center">
                    <div style="display: inline-block; background-color: #f0fdf4; border: 2px dashed #166534; border-radius: 8px; padding: 16px 32px; text-align: center;">
                      <span style="font-family: 'Courier New', Courier, monospace; font-size: 32px; font-weight: 700; letter-spacing: 6px; color: #166534; display: block;">
                        {encodedCode}
                      </span>
                    </div>
                  </td>
                </tr>
              </table>

              <!-- Expiry Notice -->
              <p style="margin: 0 0 24px 0; font-size: 14px; line-height: 1.5; color: #4b5563; text-align: center;">
                <strong>{ValidityDurationText}</strong>
              </p>

              <!-- Security Notice -->
              <div style="background-color: #f9fafb; border-left: 4px solid #166534; padding: 12px 16px; border-radius: 4px; margin: 24px 0 0 0;">
                <p style="margin: 0; font-size: 13px; line-height: 1.5; color: #4b5563;">
                  <strong>Security Note:</strong> If you did not request this password reset, please ignore this email. Never share this code with anyone.
                </p>
              </div>
            </td>
          </tr>

          <!-- Footer -->
          <tr>
            <td style="background-color: #f9fafb; padding: 20px 32px; border-top: 1px solid #e5e7eb; text-align: center;">
              <p style="margin: 0 0 8px 0; font-size: 12px; line-height: 1.4; color: #6b7280;">
                &copy; HQSCare. All rights reserved.
              </p>
              <p style="margin: 0; font-size: 11px; line-height: 1.4; color: #9ca3af;">
                This is an automated message, please do not reply directly to this email.
              </p>
            </td>
          </tr>
        </table>
      </td>
    </tr>
  </table>
</body>
</html>
""";
    }

    public static string RenderPlainText(string code)
    {
        return $"""
HQSCare - Password Reset Verification Code

You recently requested to reset the password for your HQSCare account.

Your verification code is: {code}

{ValidityDurationText}

If you did not request this password reset, please ignore this email. Never share this code with anyone.

--
HQSCare Support
""";
    }
}
