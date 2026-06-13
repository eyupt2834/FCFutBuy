using MyProject;
using System;
using System.Net;
using System.Net.Mail;
using System.Threading;
using System.Linq;

const string defaultUrl = "https://www.fut.gg/players/231747-kylian-mbappe/26-151226691/";
var playerUrl = args.Length > 0 && !args[0].StartsWith('-') ? args[0] : defaultUrl;
var platform = ParsePlatform(args);
var headless = !args.Contains("--show-browser", StringComparer.OrdinalIgnoreCase);

Console.WriteLine("FUT.GG Lowest BIN watcher");
Console.WriteLine($"URL: {playerUrl}");
Console.WriteLine($"Platform: {platform}");
Console.WriteLine();

// Delay will be chosen randomly between MIN_DELAY_SECONDS and MAX_DELAY_SECONDS each iteration
var minDelaySeconds = GetIntFromEnv("MIN_DELAY_SECONDS", 2);
var maxDelaySeconds = GetIntFromEnv("MAX_DELAY_SECONDS", 10);
var threshold = GetLongFromEnv("LOWEST_BIN_THRESHOLD", 4_500_000);

var smtpHost = "smtp.gmail.com";
var smtpPort = 587;
var smtpUser = "eyuptrgtt@gmail.com";
var smtpPass = "ejpglprhemgrytcl";
var emailFrom = smtpUser;
var emailTo = smtpUser;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (s, e) => { e.Cancel = true; cts.Cancel(); };

await using var scraper = new FutGgPriceScraper(headless);

Console.WriteLine("Starting periodic check. Press Ctrl+C to stop.");

var alerted = false;

while (!cts.IsCancellationRequested)
{
        try
        {
            Console.WriteLine("Checking page...");
            var lowestBinStr = await scraper.GetLowestBinAsync(playerUrl, platform, cts.Token);
            Console.WriteLine($"Lowest BIN ({platform}): {lowestBinStr}");

            var lowestBin = ParsePrice(lowestBinStr);

            if (lowestBin < threshold)
            {
                if (!alerted)
                {
                    Console.WriteLine($"Threshold breached: {lowestBin} < {threshold}. Sending alert...");
                    if (ValidateSmtpSettings(smtpHost, smtpUser, smtpPass, emailTo, emailFrom))
                    {
                        try
                        {
                            await SendEmailAsync(smtpHost!, smtpPort, smtpUser!, smtpPass!, emailFrom!, emailTo!, playerUrl, platform, lowestBin, cts.Token);
                            Console.WriteLine("Alert email sent.");
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"Failed to send alert email: {ex.Message}");
                        }
                    }
                    else
                    {
                        Console.WriteLine("SMTP settings not configured. Set SMTP_HOST, SMTP_PORT, SMTP_USER, SMTP_PASS, ALERT_EMAIL_TO and optionally EMAIL_FROM.");
                    }

                    alerted = true;
                }
                else
                {
                    Console.WriteLine("Already alerted for this drop; will not spam repeatedly.");
                }
            }
            else
            {
                // reset alert when price goes back above threshold
                if (alerted)
                {
                    Console.WriteLine("Price recovered above threshold; resetting alert state.");
                }
                alerted = false;
            }
        }
    catch (OperationCanceledException) when (cts.IsCancellationRequested)
    {
        break;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Error during check: {ex.Message}");
    }

    try
    {
        var delaySeconds = Random.Shared.Next(minDelaySeconds, maxDelaySeconds + 1);
        Console.WriteLine($"Next check in {delaySeconds} seconds.");
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token);
    }
    catch (OperationCanceledException) when (cts.IsCancellationRequested)
    {
        break;
    }
}

Console.WriteLine("Stopped.");

static FutGgPlatform ParsePlatform(string[] args)
{
    foreach (var arg in args)
    {
        if (arg.Equals("--pc", StringComparison.OrdinalIgnoreCase) ||
            arg.Equals("pc", StringComparison.OrdinalIgnoreCase))
        {
            return FutGgPlatform.Pc;
        }

        if (arg.Equals("--console", StringComparison.OrdinalIgnoreCase) ||
            arg.Equals("console", StringComparison.OrdinalIgnoreCase))
        {
            return FutGgPlatform.Console;
        }
    }

    return FutGgPlatform.Pc;
}

static int GetIntFromEnv(string name, int @default)
{
    var v = Environment.GetEnvironmentVariable(name);
    return int.TryParse(v, out var iv) ? iv : @default;
}

static long GetLongFromEnv(string name, long @default)
{
    var v = Environment.GetEnvironmentVariable(name);
    return long.TryParse(v, out var lv) ? lv : @default;
}

static bool ValidateSmtpSettings(string? host, string? user, string? pass, string? to, string? from)
{
    return !string.IsNullOrWhiteSpace(host) && !string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(pass) && !string.IsNullOrWhiteSpace(to) && !string.IsNullOrWhiteSpace(from);
}

static async Task SendEmailAsync(string host, int port, string user, string pass, string from, string to, string playerUrl, FutGgPlatform platform, long lowestBin, CancellationToken ct)
{
    using var msg = new MailMessage(from, to)
    {
        Subject = $"FUT.GG Alert: Lowest BIN {lowestBin} on {platform}",
        Body = $"Lowest BIN for {playerUrl} on {platform} is {lowestBin}."
    };

    using var client = new SmtpClient(host, port)
    {
        EnableSsl = true,
        Credentials = new NetworkCredential(user, pass)
    };

    await client.SendMailAsync(msg, ct);
}

static long ParsePrice(string priceText)
{
    // priceText examples: "1,234,567" or "1.234.567" or "1 234 567"
    if (string.IsNullOrWhiteSpace(priceText)) return long.MaxValue;

    var digits = priceText.Where(c => char.IsDigit(c)).ToArray();
    if (digits.Length == 0) return long.MaxValue;

    if (long.TryParse(new string(digits), out var value)) return value;
    return long.MaxValue;
}
