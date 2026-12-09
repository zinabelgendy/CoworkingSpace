using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoWorkingSpace.Api.Controllers;

// The page the password-reset email links to (Email:PasswordResetUrl).
// It reads email and token from the link and posts to /api/auth/reset-password.
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public class ResetPasswordPageController : ControllerBase
{
    [HttpGet("/reset-password")]
    public ContentResult Page() => Content(Html, "text/html; charset=utf-8");

    const string Html = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>Reset your password</title>
          <style>
            body { font-family: system-ui, sans-serif; background: #f4f5f7; margin: 0;
                   display: flex; justify-content: center; padding: 48px 16px; }
            form { background: #fff; padding: 28px; border-radius: 12px; width: 100%; max-width: 360px;
                   box-shadow: 0 2px 12px rgba(0,0,0,.08); }
            h1 { font-size: 20px; margin: 0 0 16px; }
            label { display: block; font-size: 14px; margin: 12px 0 4px; }
            input { width: 100%; box-sizing: border-box; padding: 10px; font-size: 15px;
                    border: 1px solid #c8ccd2; border-radius: 8px; }
            button { margin-top: 20px; width: 100%; padding: 11px; font-size: 15px; border: 0;
                     border-radius: 8px; background: #1f6feb; color: #fff; cursor: pointer; }
            button:disabled { opacity: .6; }
            #msg { margin-top: 14px; font-size: 14px; }
            .err { color: #b42318; } .ok { color: #067647; }
          </style>
        </head>
        <body>
          <form id="f">
            <h1>Reset your password</h1>
            <label for="p1">New password (8+ characters with uppercase, lowercase, a number and a symbol)</label>
            <input id="p1" type="password" minlength="8" required autocomplete="new-password">
            <label for="p2">Repeat new password</label>
            <input id="p2" type="password" minlength="8" required autocomplete="new-password">
            <button id="b" type="submit">Save new password</button>
            <div id="msg"></div>
          </form>
          <script>
            const q = new URLSearchParams(location.search);
            const email = q.get('email'), token = q.get('token');
            const msg = document.getElementById('msg'), btn = document.getElementById('b');
            const show = (text, ok) => { msg.textContent = text; msg.className = ok ? 'ok' : 'err'; };
            if (!email || !token) { show('This link is incomplete. Request a new reset email.'); btn.disabled = true; }
            document.getElementById('f').addEventListener('submit', async e => {
              e.preventDefault();
              const p1 = document.getElementById('p1').value, p2 = document.getElementById('p2').value;
              if (p1 !== p2) return show('The two passwords do not match.');
              btn.disabled = true;
              try {
                const r = await fetch('/api/auth/reset-password', {
                  method: 'POST', headers: { 'Content-Type': 'application/json' },
                  body: JSON.stringify({ email, token, newPassword: p1 }) });
                const text = await r.text();
                let body; try { body = JSON.parse(text); } catch { body = text; }
                const message = Array.isArray(body) ? body.join(' ')
                  : (body && body.message) || (typeof body === 'string' ? body : 'Something went wrong.');
                show(message, r.ok);
                if (r.ok) { document.getElementById('p1').disabled = document.getElementById('p2').disabled = true; return; }
              } catch { show('Could not reach the server. Try again.'); }
              btn.disabled = false;
            });
          </script>
        </body>
        </html>
        """;
}
