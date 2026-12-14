using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// Почтовый аккаунт: адреса серверов IMAP/SMTP. Пароль здесь НЕ хранится —
/// он передаётся отдельно в ConnectAsync/SendAsync и никуда не записывается.
/// </summary>
public sealed class MailAccount
{
    public string Email { get; set; } = "";
    public string ImapHost { get; set; } = "";
    public int ImapPort { get; set; } = 993;
    public string SmtpHost { get; set; } = "";
    public int SmtpPort { get; set; } = 587;

    /// <summary>true — STARTTLS (обычно порт 587); false — сразу SSL/TLS (обычно порт 465).
    /// Открытый текст без шифрования не используется никогда: пароль по незашифрованному
    /// каналу не отправляется.</summary>
    public bool SmtpStartTls { get; set; } = true;

    // домен -> (imap host, imap port, smtp host, smtp port, starttls)
    private static readonly Dictionary<string, (string Imap, int ImapPort, string Smtp, int SmtpPort, bool StartTls)> Presets = new()
    {
        ["gmail.com"] = ("imap.gmail.com", 993, "smtp.gmail.com", 587, true),
        ["yandex.ru"] = ("imap.yandex.ru", 993, "smtp.yandex.ru", 465, false),
        ["ya.ru"] = ("imap.yandex.ru", 993, "smtp.yandex.ru", 465, false),
        ["mail.ru"] = ("imap.mail.ru", 993, "smtp.mail.ru", 465, false),
        ["bk.ru"] = ("imap.mail.ru", 993, "smtp.mail.ru", 465, false),
        ["inbox.ru"] = ("imap.mail.ru", 993, "smtp.mail.ru", 465, false),
        ["list.ru"] = ("imap.mail.ru", 993, "smtp.mail.ru", 465, false),
        ["outlook.com"] = ("outlook.office365.com", 993, "smtp.office365.com", 587, true),
        ["hotmail.com"] = ("outlook.office365.com", 993, "smtp.office365.com", 587, true),
        ["icloud.com"] = ("imap.mail.me.com", 993, "smtp.mail.me.com", 587, true),
    };

    /// <summary>Подобрать серверы по домену адреса. null — домен незнакомый,
    /// хосты нужно ввести вручную. Для Gmail/Яндекса/Mail.ru/iCloud нужен
    /// «пароль приложения», а не обычный пароль от аккаунта.</summary>
    public static MailAccount? Guess(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        email = email.Trim();
        int at = email.LastIndexOf('@');
        if (at <= 0 || at == email.Length - 1) return null;
        if (email.Any(char.IsWhiteSpace)) return null;
        string domain = email[(at + 1)..].ToLowerInvariant();
        if (!Presets.TryGetValue(domain, out var p)) return null;
        return new MailAccount
        {
            Email = email,
            ImapHost = p.Imap,
            ImapPort = p.ImapPort,
            SmtpHost = p.Smtp,
            SmtpPort = p.SmtpPort,
            SmtpStartTls = p.StartTls,
        };
    }

    public override string ToString() => Email;
}

/// <summary>Письмо в списке. Preview пока всегда пустой: доставать кусок тела
/// для каждой строки списка — отдельный запрос на письмо, дорого и криво
/// для multipart; тело читается через ReadBodyAsync при открытии.</summary>
public sealed record MailMessageInfo(long Uid, string From, string Subject, DateTimeOffset Date, bool Seen, string Preview);

/// <summary>Понятная ошибка почты: текст сервера или сети. Пароль в текст не попадает никогда.</summary>
public sealed class MailException(string message) : Exception(message);

/// <summary>
/// Почтовый клиент напрямую к серверу пользователя, без посредников:
/// IMAP поверх TLS (993) для чтения и SMTP (STARTTLS 587 / SSL 465) для отправки,
/// всё вручную на TcpClient + SslStream, без MailKit и новых пакетов.
///
/// Вход — LOGIN с паролем приложения (OAuth нет: Gmail/Яндекс/Mail.ru/iCloud
/// требуют именно пароль приложения для IMAP/SMTP). Пароль не логируется,
/// не сохраняется в объекте и не попадает в исключения.
/// </summary>
public sealed class MailClient : IDisposable
{
    static MailClient()
    {
        // windows-1251 и прочие кодовые страницы (в приложении провайдер уже
        // зарегистрирован в App.xaml.cs, повторная регистрация безвредна)
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { /* есть ручной фолбэк для 1251 */ }
    }

    private readonly SemaphoreSlim _gate = new(1, 1); // одно IMAP-соединение — команды по очереди
    private TcpClient? _tcp;
    private Stream? _stream;
    private LineReader? _reader;
    private MailAccount? _account;
    private int _tag;
    private int _exists; // писем в INBOX по последнему ответу сервера
    private bool _disposed;

    public bool IsConnected => _reader != null;

    /// <summary>Аккаунт текущего IMAP-подключения (без пароля), null — не подключены.</summary>
    public MailAccount? Account => _account;

    // ---------- IMAP ----------

    /// <summary>Подключиться по IMAP (TLS), LOGIN паролем приложения, выбрать INBOX.</summary>
    public async Task ConnectAsync(MailAccount acc, string password, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(acc);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            CloseSocket();
            using var timeout = LinkedTimeout(ct, 30);
            var token = timeout.Token;
            try
            {
                _tcp = new TcpClient();
                await _tcp.ConnectAsync(acc.ImapHost, acc.ImapPort, token).ConfigureAwait(false);
                var ssl = new SslStream(_tcp.GetStream(), leaveInnerStreamOpen: false);
                await ssl.AuthenticateAsClientAsync(
                    new SslClientAuthenticationOptions
                    {
                        TargetHost = acc.ImapHost,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    }, token).ConfigureAwait(false);
                _stream = ssl;
                _reader = new LineReader(ssl);

                var greeting = await ReadImapResponseAsync(token).ConfigureAwait(false);
                if (greeting.Text.StartsWith("* BYE", StringComparison.OrdinalIgnoreCase))
                    throw new MailException($"Почтовый сервер отказал в подключении: {AfterStatus(greeting.Text)}");
                if (!greeting.Text.StartsWith("* OK", StringComparison.OrdinalIgnoreCase) &&
                    !greeting.Text.StartsWith("* PREAUTH", StringComparison.OrdinalIgnoreCase))
                    throw new MailException($"Неожиданный ответ почтового сервера: {greeting.Text}");

                // пароль только в этой строке на проводе: не логируем, в ошибки не кладём
                await ImapCommandAsync($"LOGIN {Quote(acc.Email)} {Quote(password)}", "LOGIN", token).ConfigureAwait(false);
                await ImapCommandAsync("SELECT INBOX", "SELECT", token).ConfigureAwait(false);
                _account = acc;
            }
            catch (MailException) { CloseSocket(); throw; }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                CloseSocket();
                throw new MailException($"Почтовый сервер {acc.ImapHost} не отвечает (тайм-аут подключения).");
            }
            catch (OperationCanceledException) { CloseSocket(); throw; }
            catch (Exception ex)
            {
                CloseSocket();
                throw new MailException($"Не удалось подключиться к {acc.ImapHost}:{acc.ImapPort} — {ex.Message}");
            }
        }
        finally { _gate.Release(); }
    }

    /// <summary>Сколько непрочитанных писем в INBOX.</summary>
    public async Task<int> UnreadCountAsync(CancellationToken ct = default)
    {
        var uids = await SearchUidsAsync("UNSEEN", null, ct).ConfigureAwait(false);
        return uids.Count;
    }

    /// <summary>
    /// Последние письма (новые сверху): From/Subject/Date/Seen.
    /// search — поиск по тексту письма (заголовки и тело), null — просто последние.
    /// Чтение списка не помечает письма прочитанными (BODY.PEEK).
    /// </summary>
    public async Task<List<MailMessageInfo>> ListAsync(int count = 30, string? search = null, CancellationToken ct = default)
    {
        count = Math.Clamp(count, 1, 200);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureConnected();
            using var timeout = LinkedTimeout(ct, 60);
            var token = timeout.Token;
            const string items = "(UID FLAGS INTERNALDATE BODY.PEEK[HEADER.FIELDS (FROM SUBJECT DATE)])";
            List<ImapResponse> responses;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var found = await SearchUidsLockedAsync("TEXT", Encoding.UTF8.GetBytes(search.Trim()), token).ConfigureAwait(false);
                if (found.Count == 0) return [];
                var take = found.Skip(Math.Max(0, found.Count - count));
                responses = await ImapCommandAsync($"UID FETCH {string.Join(",", take)} {items}", "UID FETCH", token).ConfigureAwait(false);
            }
            else
            {
                await ImapCommandAsync("NOOP", "NOOP", token).ConfigureAwait(false); // освежить EXISTS
                if (_exists == 0) return [];
                int from = Math.Max(1, _exists - count + 1);
                responses = await ImapCommandAsync($"FETCH {from}:{_exists} {items}", "FETCH", token).ConfigureAwait(false);
            }
            var list = new List<MailMessageInfo>();
            foreach (var r in responses)
                if (ParseFetchInfo(r) is { } info) list.Add(info);
            list.Sort((a, b) => b.Uid.CompareTo(a.Uid)); // новые сверху
            return list;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new MailException("Почтовый сервер не отвечает (тайм-аут).");
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Текст письма: text/plain из multipart (base64/quoted-printable,
    /// charset в т.ч. windows-1251); если plain нет — text/html с грубой
    /// чисткой тегов. Письмо скачивается целиком, вложения не разбираются
    /// (большое вложение = долгая загрузка), прочитанным не помечается.
    /// </summary>
    public async Task<string> ReadBodyAsync(long uid, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureConnected();
            using var timeout = LinkedTimeout(ct, 120);
            var responses = await ImapCommandAsync($"UID FETCH {uid} (BODY.PEEK[])", "UID FETCH", timeout.Token).ConfigureAwait(false);
            foreach (var r in responses)
                if (r.Literals.Count > 0 && r.Text.Contains("FETCH", StringComparison.OrdinalIgnoreCase))
                    return ExtractText(r.Literals[0]);
            throw new MailException("Письмо не найдено на сервере (возможно, уже удалено).");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new MailException("Почтовый сервер не отвечает (тайм-аут загрузки письма).");
        }
        finally { _gate.Release(); }
    }

    /// <summary>Пометить письмо прочитанным (\Seen).</summary>
    public async Task MarkSeenAsync(long uid, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureConnected();
            using var timeout = LinkedTimeout(ct, 30);
            await ImapCommandAsync($@"UID STORE {uid} +FLAGS.SILENT (\Seen)", "UID STORE", timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new MailException("Почтовый сервер не отвечает (тайм-аут).");
        }
        finally { _gate.Release(); }
    }

    private async Task<List<long>> SearchUidsAsync(string criterion, byte[]? literal, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureConnected();
            using var timeout = LinkedTimeout(ct, 60);
            return await SearchUidsLockedAsync(criterion, literal, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new MailException("Почтовый сервер не отвечает (тайм-аут).");
        }
        finally { _gate.Release(); }
    }

    /// <summary>UID SEARCH; literal — текст поиска в UTF-8 (CHARSET UTF-8), чтобы кириллица искалась.</summary>
    private async Task<List<long>> SearchUidsLockedAsync(string criterion, byte[]? literal, CancellationToken token)
    {
        string command = literal == null
            ? $"UID SEARCH {criterion}"
            : $"UID SEARCH CHARSET UTF-8 {criterion}";
        var responses = await ImapCommandAsync(command, "UID SEARCH", token, literal).ConfigureAwait(false);
        var uids = new List<long>();
        foreach (var r in responses)
        {
            var m = Regex.Match(r.Text, @"^\* SEARCH(.*)$", RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            foreach (var part in m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (long.TryParse(part, out long uid)) uids.Add(uid);
        }
        return uids;
    }

    private sealed record ImapResponse(string Text, List<byte[]> Literals);

    /// <summary>
    /// Одна IMAP-команда: отправить, собрать untagged-ответы до tagged.
    /// literal — байты, посылаемые после continuation («+ ...»).
    /// Текст команды в исключения не попадает (в LOGIN пароль).
    /// </summary>
    private async Task<List<ImapResponse>> ImapCommandAsync(string command, string verb, CancellationToken token, byte[]? literal = null)
    {
        string tag = "a" + (++_tag).ToString("D3", CultureInfo.InvariantCulture);
        string line = literal == null ? $"{tag} {command}" : $"{tag} {command} {{{literal.Length}}}";
        await WriteLineAsync(_stream!, line, token).ConfigureAwait(false);

        var untagged = new List<ImapResponse>();
        if (literal != null)
        {
            while (true)
            {
                var r = await ReadImapResponseAsync(token).ConfigureAwait(false);
                if (r.Text.StartsWith("+")) break; // сервер ждёт литерал
                if (r.Text.StartsWith("* BYE", StringComparison.OrdinalIgnoreCase))
                    throw new MailException($"Почтовый сервер закрыл соединение: {AfterStatus(r.Text)}");
                if (r.Text.StartsWith(tag + " ", StringComparison.Ordinal))
                    throw new MailException($"Почтовый сервер отклонил {verb}: {AfterStatus(r.Text)}");
                untagged.Add(r);
            }
            await _stream!.WriteAsync(literal, token).ConfigureAwait(false);
            await WriteLineAsync(_stream, "", token).ConfigureAwait(false);
        }

        while (true)
        {
            var r = await ReadImapResponseAsync(token).ConfigureAwait(false);
            if (r.Text.StartsWith(tag + " ", StringComparison.Ordinal))
            {
                string rest = r.Text[(tag.Length + 1)..];
                if (rest.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
                    return untagged;
                // NO / BAD: текст сервера понятен человеку («[AUTHENTICATIONFAILED] ...»)
                throw new MailException($"Почтовый сервер отклонил {verb}: {AfterStatus(rest)}");
            }
            if (r.Text.StartsWith("* BYE", StringComparison.OrdinalIgnoreCase))
                throw new MailException($"Почтовый сервер закрыл соединение: {AfterStatus(r.Text)}");
            var exists = Regex.Match(r.Text, @"^\* (\d+) EXISTS", RegexOptions.IgnoreCase);
            if (exists.Success && int.TryParse(exists.Groups[1].Value, out int n)) _exists = n;
            untagged.Add(r);
        }
    }

    /// <summary>
    /// Прочитать один ответ IMAP, склеив литералы {n}: в тексте на их месте
    /// стоит плейсхолдер \u0001индекс\u0002, сами байты — в Literals.
    /// </summary>
    private async Task<ImapResponse> ReadImapResponseAsync(CancellationToken token)
    {
        var reader = _reader!;
        var literals = new List<byte[]>();
        string text = await reader.ReadLineAsync(token).ConfigureAwait(false);
        while (true)
        {
            var m = Regex.Match(text, @"\{(\d+)\+?\}$");
            if (!m.Success) break;
            int size = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            byte[] bytes = await reader.ReadExactAsync(size, token).ConfigureAwait(false);
            text = text[..m.Index] + $"\u0001{literals.Count}\u0002";
            literals.Add(bytes);
            text += await reader.ReadLineAsync(token).ConfigureAwait(false); // остаток строки после литерала
        }
        return new ImapResponse(text, literals);
    }

    private static MailMessageInfo? ParseFetchInfo(ImapResponse r)
    {
        if (!r.Text.Contains("FETCH", StringComparison.OrdinalIgnoreCase)) return null;
        var uidMatch = Regex.Match(r.Text, @"\bUID (\d+)");
        if (!uidMatch.Success || !long.TryParse(uidMatch.Groups[1].Value, out long uid)) return null;
        var flagsMatch = Regex.Match(r.Text, @"FLAGS \(([^)]*)\)", RegexOptions.IgnoreCase);
        bool seen = flagsMatch.Success &&
                    flagsMatch.Groups[1].Value.Contains(@"\Seen", StringComparison.OrdinalIgnoreCase);
        var internalMatch = Regex.Match(r.Text, @"INTERNALDATE ""([^""]+)""", RegexOptions.IgnoreCase);

        string from = "", subject = "";
        string? dateHeader = null;
        if (r.Literals.Count > 0)
        {
            var headers = ParseHeaders(DecodeBytesSmart(r.Literals[0]));
            if (headers.TryGetValue("From", out var f)) from = DecodeHeader(f).Trim();
            if (headers.TryGetValue("Subject", out var s)) subject = DecodeHeader(s).Trim();
            headers.TryGetValue("Date", out dateHeader);
        }
        var date = ParseMailDate(dateHeader, internalMatch.Success ? internalMatch.Groups[1].Value : null);
        return new MailMessageInfo(uid, from, subject, date, seen, "");
    }

    private void EnsureConnected()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_reader == null || _stream == null)
            throw new MailException("Нет подключения к почте — сначала ConnectAsync.");
    }

    private static string Quote(string value) =>
        "\"" + value.Replace("\r", "").Replace("\n", "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    /// <summary>Текст после «* BYE» / «NO» / «BAD» — человеческая часть ответа сервера.</summary>
    private static string AfterStatus(string text)
    {
        var m = Regex.Match(text, @"^(?:\* )?(?:OK|NO|BAD|BYE|PREAUTH)\b\s*(.*)$",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        string rest = m.Success ? m.Groups[1].Value.Trim() : text.Trim();
        return rest.Length > 0 ? rest : text.Trim();
    }

    // ---------- SMTP ----------

    /// <summary>
    /// Отправить письмо напрямую через SMTP сервера пользователя.
    /// STARTTLS на 587, сразу SSL на 465 (по MailAccount.SmtpStartTls),
    /// AUTH LOGIN паролем приложения. to — один адрес или несколько через запятую.
    /// Если subject пустой, а inReplyToSubject задан — тема станет «Re: ...».
    /// IMAP-подключение для отправки не нужно.
    /// </summary>
    public async Task SendAsync(MailAccount acc, string password, string to, string subject, string body,
        string? inReplyToSubject = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(acc);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var recipients = (to ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(a => a.Contains('@') && !a.Any(char.IsWhiteSpace)).ToList();
        if (recipients.Count == 0)
            throw new MailException("Не указан адрес получателя.");
        string finalSubject = ResolveSubject(subject, inReplyToSubject);
        byte[] message = Encoding.UTF8.GetBytes(
            BuildMessage(acc.Email, recipients, finalSubject, body ?? "", DateTimeOffset.Now));

        using var timeout = LinkedTimeout(ct, 60);
        var token = timeout.Token;
        using var tcp = new TcpClient();
        try
        {
            await tcp.ConnectAsync(acc.SmtpHost, acc.SmtpPort, token).ConfigureAwait(false);
            Stream stream = tcp.GetStream();
            if (!acc.SmtpStartTls)
                stream = await WrapTlsAsync(stream, acc.SmtpHost, token).ConfigureAwait(false);
            var reader = new LineReader(stream);

            await SmtpExpectAsync(reader, "подключение", token, 220).ConfigureAwait(false);
            var extensions = await SmtpEhloAsync(stream, reader, token).ConfigureAwait(false);

            if (acc.SmtpStartTls)
            {
                if (!extensions.Contains("STARTTLS"))
                    throw new MailException(
                        $"Сервер {acc.SmtpHost} не предложил STARTTLS — отправлять пароль по открытому каналу не будем.");
                await WriteLineAsync(stream, "STARTTLS", token).ConfigureAwait(false);
                await SmtpExpectAsync(reader, "STARTTLS", token, 220).ConfigureAwait(false);
                stream = await WrapTlsAsync(stream, acc.SmtpHost, token).ConfigureAwait(false);
                reader = new LineReader(stream);
                extensions = await SmtpEhloAsync(stream, reader, token).ConfigureAwait(false);
            }

            await SmtpAuthAsync(stream, reader, acc.Email, password, extensions, token).ConfigureAwait(false);

            await WriteLineAsync(stream, $"MAIL FROM:<{CleanAddress(acc.Email)}>", token).ConfigureAwait(false);
            await SmtpExpectAsync(reader, "MAIL FROM", token, 250).ConfigureAwait(false);
            foreach (string rcpt in recipients)
            {
                await WriteLineAsync(stream, $"RCPT TO:<{CleanAddress(rcpt)}>", token).ConfigureAwait(false);
                await SmtpExpectAsync(reader, $"получатель {rcpt}", token, 250, 251).ConfigureAwait(false);
            }
            await WriteLineAsync(stream, "DATA", token).ConfigureAwait(false);
            await SmtpExpectAsync(reader, "DATA", token, 354).ConfigureAwait(false);
            await stream.WriteAsync(message, token).ConfigureAwait(false);
            // тело в base64, строк из одной точки быть не может; финальная точка по протоколу
            await WriteLineAsync(stream, ".", token).ConfigureAwait(false);
            await SmtpExpectAsync(reader, "отправка письма", token, 250).ConfigureAwait(false);

            try
            {
                await WriteLineAsync(stream, "QUIT", token).ConfigureAwait(false);
                await SmtpReadReplyAsync(reader, token).ConfigureAwait(false);
            }
            catch { /* письмо уже принято, QUIT — вежливость */ }
            if (stream is SslStream ssl) await ssl.DisposeAsync().ConfigureAwait(false);
        }
        catch (MailException) { throw; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new MailException($"Сервер {acc.SmtpHost} не отвечает (тайм-аут отправки).");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new MailException($"Не удалось отправить через {acc.SmtpHost}:{acc.SmtpPort} — {ex.Message}");
        }
    }

    private static async Task<SslStream> WrapTlsAsync(Stream inner, string host, CancellationToken token)
    {
        var ssl = new SslStream(inner, leaveInnerStreamOpen: false);
        await ssl.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = host,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            }, token).ConfigureAwait(false);
        return ssl;
    }

    private static async Task<HashSet<string>> SmtpEhloAsync(Stream stream, LineReader reader, CancellationToken token)
    {
        await WriteLineAsync(stream, "EHLO lagoon.local", token).ConfigureAwait(false);
        var (code, lines) = await SmtpReadReplyAsync(reader, token).ConfigureAwait(false);
        if (code != 250)
            throw new MailException($"Сервер отклонил EHLO: {string.Join(" ", lines)}");
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1)) // первая строка — приветствие, дальше расширения
        {
            string ext = line.Trim();
            if (ext.Length == 0) continue;
            extensions.Add(ext.Split([' ', '='])[0]);
            if (ext.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase))
                foreach (string mech in ext[4..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    extensions.Add("AUTH " + mech.TrimStart('='));
        }
        return extensions;
    }

    private static async Task SmtpAuthAsync(Stream stream, LineReader reader, string email, string password,
        HashSet<string> extensions, CancellationToken token)
    {
        bool authAdvertised = extensions.Any(e => e.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase));
        if (!authAdvertised || extensions.Contains("AUTH LOGIN"))
        {
            await WriteLineAsync(stream, "AUTH LOGIN", token).ConfigureAwait(false);
            await SmtpExpectAsync(reader, "AUTH LOGIN", token, 334).ConfigureAwait(false);
            await WriteLineAsync(stream, Convert.ToBase64String(Encoding.UTF8.GetBytes(email)), token).ConfigureAwait(false);
            await SmtpExpectAsync(reader, "AUTH LOGIN (логин)", token, 334).ConfigureAwait(false);
            // пароль только base64 на проводе внутри TLS; в ошибки и логи не попадает
            await WriteLineAsync(stream, Convert.ToBase64String(Encoding.UTF8.GetBytes(password)), token).ConfigureAwait(false);
            await SmtpExpectAsync(reader, "вход (проверьте пароль приложения)", token, 235).ConfigureAwait(false);
        }
        else if (extensions.Contains("AUTH PLAIN"))
        {
            string plain = Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{email}\0{password}"));
            await WriteLineAsync(stream, "AUTH PLAIN " + plain, token).ConfigureAwait(false);
            await SmtpExpectAsync(reader, "вход (проверьте пароль приложения)", token, 235).ConfigureAwait(false);
        }
        else
        {
            throw new MailException("Сервер не поддерживает AUTH LOGIN — войти с паролем приложения не получится.");
        }
    }

    private static async Task<(int Code, List<string> Lines)> SmtpReadReplyAsync(LineReader reader, CancellationToken token)
    {
        var lines = new List<string>();
        while (true)
        {
            string line = await reader.ReadLineAsync(token).ConfigureAwait(false);
            if (line.Length < 3 || !int.TryParse(line[..3], out int code))
                throw new MailException($"Непонятный ответ SMTP-сервера: {line}");
            lines.Add(line.Length > 4 ? line[4..] : "");
            if (line.Length < 4 || line[3] != '-') return (code, lines); // "250-..." продолжается, "250 ..." — конец
        }
    }

    private static async Task SmtpExpectAsync(LineReader reader, string what, CancellationToken token, params int[] codes)
    {
        var (code, lines) = await SmtpReadReplyAsync(reader, token).ConfigureAwait(false);
        if (!codes.Contains(code))
            throw new MailException($"SMTP: {what} — сервер ответил {code}: {string.Join(" ", lines).Trim()}");
    }

    private static string CleanAddress(string address) =>
        address.Trim().Trim('<', '>').Replace("\r", "").Replace("\n", "").Replace(" ", "");

    // ---------- чистые функции (тестируются без сети) ----------

    private static readonly Regex EncodedWord = new(@"=\?([^?\s]+)\?([BbQq])\?([^?]*)\?=", RegexOptions.Compiled);

    /// <summary>
    /// Декодировать заголовок с encoded-word (RFC 2047): =?UTF-8?B?...?=,
    /// =?windows-1251?Q?...?= и т.п. Пробелы между соседними encoded-word
    /// убираются по стандарту. Битый encoded-word остаётся как есть.
    /// </summary>
    internal static string DecodeHeader(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var matches = EncodedWord.Matches(value);
        if (matches.Count == 0) return value;
        var sb = new StringBuilder();
        int pos = 0;
        for (int i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            string gap = value[pos..m.Index];
            // пробел/перенос между двумя encoded-word — не часть текста
            bool dropGap = i > 0 && gap.Trim().Length == 0;
            if (!dropGap) sb.Append(gap);
            sb.Append(DecodeEncodedWord(m) ?? m.Value);
            pos = m.Index + m.Length;
        }
        sb.Append(value[pos..]);
        return sb.ToString();
    }

    private static string? DecodeEncodedWord(Match m)
    {
        string charset = m.Groups[1].Value;
        string encoding = m.Groups[2].Value;
        string text = m.Groups[3].Value;
        try
        {
            byte[] bytes;
            if (encoding.Equals("B", StringComparison.OrdinalIgnoreCase))
            {
                string b64 = text.Trim();
                b64 = b64.PadRight((b64.Length + 3) / 4 * 4, '=');
                bytes = Convert.FromBase64String(b64);
            }
            else // Q: как quoted-printable, но '_' означает пробел
            {
                var list = new List<byte>();
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == '_') list.Add((byte)' ');
                    else if (c == '=' && i + 2 < text.Length &&
                             int.TryParse(text.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out int b))
                    {
                        list.Add((byte)b);
                        i += 2;
                    }
                    else list.Add((byte)c);
                }
                bytes = [.. list];
            }
            return DecodeBytes(bytes, charset);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Quoted-printable в байты: =XX и мягкие переносы «=\r\n». '_' здесь НЕ пробел (это только в заголовках).</summary>
    internal static byte[] DecodeQuotedPrintableBytes(string input)
    {
        var bytes = new List<byte>(input.Length);
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '=')
            {
                if (i + 2 < input.Length && input[i + 1] == '\r' && input[i + 2] == '\n') { i += 2; continue; }
                if (i + 1 < input.Length && input[i + 1] == '\n') { i += 1; continue; }
                if (i + 2 < input.Length &&
                    int.TryParse(input.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out int b))
                {
                    bytes.Add((byte)b);
                    i += 2;
                    continue;
                }
                bytes.Add((byte)'=');
            }
            else if (c < 128) bytes.Add((byte)c);
            else bytes.AddRange(Encoding.UTF8.GetBytes(c.ToString())); // сырой 8-битный символ — как есть в UTF-8
        }
        return [.. bytes];
    }

    /// <summary>Quoted-printable в текст (по умолчанию UTF-8).</summary>
    internal static string DecodeQuotedPrintable(string input, Encoding? encoding = null) =>
        (encoding ?? Encoding.UTF8).GetString(DecodeQuotedPrintableBytes(input ?? ""));

    /// <summary>Грубая чистка HTML в текст: script/style/head выкидываются,
    /// br и закрывающие блочные теги — переносы, сущности декодируются.</summary>
    internal static string StripHtml(string? html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        string s = html;
        s = Regex.Replace(s, @"<!--.*?-->", "", RegexOptions.Singleline);
        s = Regex.Replace(s, @"<(script|style|head)\b[^>]*>.*?</\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<li\b[^>]*>", "\n• ", RegexOptions.IgnoreCase);
        // </li> без переноса: перенос даёт следующий <li>, иначе пустые строки между пунктами
        s = Regex.Replace(s, @"</(p|div|tr|h[1-6]|blockquote|table|ul|ol)>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", "");
        s = WebUtility.HtmlDecode(s).Replace('\u00A0', ' ');
        s = s.Replace("\r\n", "\n").Replace('\r', '\n');
        s = Regex.Replace(s, @"[ \t]+\n", "\n");
        s = Regex.Replace(s, @"\n{3,}", "\n\n");
        return s.Trim();
    }

    /// <summary>Текст из сырого письма (RFC 822/MIME): первый text/plain,
    /// иначе text/html после StripHtml, иначе пустая строка.</summary>
    internal static string ExtractText(byte[] message)
    {
        var (plain, html) = ExtractParts(message);
        string text = plain ?? (html != null ? StripHtml(html) : "");
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
    }

    private static (string? Plain, string? Html) ExtractParts(byte[] message)
    {
        var (headerBytes, bodyBytes) = SplitHeadersBody(message);
        var headers = ParseHeaders(DecodeBytesSmart(headerBytes));
        headers.TryGetValue("Content-Type", out string? contentType);
        headers.TryGetValue("Content-Transfer-Encoding", out string? transfer);
        var (type, parms) = ParseContentType(contentType);
        transfer = (transfer ?? "").Trim().ToLowerInvariant();

        if (type.StartsWith("multipart/") && parms.TryGetValue("boundary", out string? boundary) && boundary.Length > 0)
        {
            string? plain = null, html = null;
            foreach (byte[] part in SplitMultipart(bodyBytes, boundary))
            {
                var (p, h) = ExtractParts(part);
                plain ??= p;
                html ??= h;
                if (plain != null && html != null) break;
            }
            return (plain, html);
        }
        if (type == "message/rfc822")
            return ExtractParts(DecodeTransfer(bodyBytes, transfer));
        if (type is "" or "text/plain" or "text")
            return (DecodeBytes(DecodeTransfer(bodyBytes, transfer), Parm(parms, "charset")), null);
        if (type == "text/html")
            return (null, DecodeBytes(DecodeTransfer(bodyBytes, transfer), Parm(parms, "charset")));
        return (null, null); // вложение и прочее — не текст
    }

    private static string? Parm(Dictionary<string, string> parms, string name) =>
        parms.TryGetValue(name, out string? v) ? v : null;

    private static byte[] DecodeTransfer(byte[] body, string transfer)
    {
        switch (transfer)
        {
            case "base64":
                try
                {
                    string b64 = Regex.Replace(Encoding.Latin1.GetString(body), @"[^A-Za-z0-9+/=]", "");
                    return Convert.FromBase64String(b64);
                }
                catch { return body; }
            case "quoted-printable":
                return DecodeQuotedPrintableBytes(Encoding.Latin1.GetString(body));
            default: // 7bit / 8bit / binary / нет заголовка
                return body;
        }
    }

    private static List<byte[]> SplitMultipart(byte[] body, string boundary)
    {
        // Latin1 — байт-в-байт, резать можно строкой, не теряя содержимое
        string text = Encoding.Latin1.GetString(body);
        string delim = "--" + boundary;
        var parts = new List<byte[]>();
        string[] segments = text.Split(delim);
        for (int i = 1; i < segments.Length; i++) // [0] — преамбула до первого разделителя
        {
            string seg = segments[i];
            if (seg.StartsWith("--")) break; // финальный разделитель
            seg = seg.TrimStart(' ', '\t');
            if (seg.StartsWith("\r\n")) seg = seg[2..];
            else if (seg.StartsWith('\n')) seg = seg[1..];
            if (seg.EndsWith("\r\n")) seg = seg[..^2]; // CRLF перед разделителем — часть разделителя
            else if (seg.EndsWith('\n')) seg = seg[..^1];
            parts.Add(Encoding.Latin1.GetBytes(seg));
        }
        return parts;
    }

    private static (byte[] Headers, byte[] Body) SplitHeadersBody(byte[] message)
    {
        for (int i = 0; i + 3 < message.Length; i++)
            if (message[i] == '\r' && message[i + 1] == '\n' && message[i + 2] == '\r' && message[i + 3] == '\n')
                return (message[..i], message[(i + 4)..]);
        for (int i = 0; i + 1 < message.Length; i++)
            if (message[i] == '\n' && message[i + 1] == '\n')
                return (message[..i], message[(i + 2)..]);
        return (message, []); // только заголовки, тела нет
    }

    /// <summary>Заголовки письма: развёрнутые (folding), имена без учёта регистра, первое значение.</summary>
    internal static Dictionary<string, string> ParseHeaders(string headerText)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? name = null;
        var value = new StringBuilder();
        void Flush()
        {
            if (name != null && !headers.ContainsKey(name))
                headers[name] = value.ToString().Trim();
            name = null;
            value.Clear();
        }
        foreach (string rawLine in headerText.Replace("\r\n", "\n").Split('\n'))
        {
            if (rawLine.Length > 0 && (rawLine[0] == ' ' || rawLine[0] == '\t') && name != null)
            {
                value.Append(' ').Append(rawLine.Trim()); // продолжение заголовка
                continue;
            }
            Flush();
            int colon = rawLine.IndexOf(':');
            if (colon <= 0) continue;
            name = rawLine[..colon].Trim();
            value.Append(rawLine[(colon + 1)..].Trim());
        }
        Flush();
        return headers;
    }

    private static (string Type, Dictionary<string, string> Parms) ParseContentType(string? value)
    {
        var parms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(value)) return ("", parms);
        string[] chunks = value.Split(';');
        string type = chunks[0].Trim().ToLowerInvariant();
        foreach (string chunk in chunks.Skip(1))
        {
            int eq = chunk.IndexOf('=');
            if (eq <= 0) continue;
            string key = chunk[..eq].Trim().ToLowerInvariant();
            string val = chunk[(eq + 1)..].Trim().Trim('"');
            parms[key] = val;
        }
        return (type, parms);
    }

    /// <summary>Тема ответа: явная тема как есть; пустая + исходная — «Re: исходная» без дублей Re:.</summary>
    internal static string ResolveSubject(string? subject, string? inReplyToSubject)
    {
        string clean = CleanHeaderLine(subject);
        if (clean.Length > 0) return clean;
        string original = CleanHeaderLine(inReplyToSubject);
        if (original.Length == 0) return "";
        while (true)
        {
            var m = Regex.Match(original, @"^(re|fw|fwd)(\[\d+\])?\s*:\s*", RegexOptions.IgnoreCase);
            if (!m.Success) break;
            original = original[m.Length..];
        }
        return "Re: " + original;
    }

    private static string CleanHeaderLine(string? value) =>
        Regex.Replace(value ?? "", @"[\r\n]+", " ").Trim(); // CRLF в заголовке — инъекция чужих заголовков

    /// <summary>Собрать письмо для SMTP DATA: UTF-8, тема encoded-word при необходимости, тело base64.</summary>
    internal static string BuildMessage(string from, IReadOnlyList<string> recipients, string subject, string body, DateTimeOffset date)
    {
        var sb = new StringBuilder();
        string domain = from.Contains('@') ? from[(from.LastIndexOf('@') + 1)..] : "lagoon.local";
        sb.Append("From: ").Append(CleanAddress(from)).Append("\r\n");
        sb.Append("To: ").Append(string.Join(", ", recipients.Select(CleanAddress))).Append("\r\n");
        sb.Append("Subject: ").Append(EncodeHeaderValue(CleanHeaderLine(subject))).Append("\r\n");
        sb.Append("Date: ").Append(FormatMailDate(date)).Append("\r\n");
        sb.Append("Message-ID: <").Append(Guid.NewGuid().ToString("N")).Append('@').Append(domain).Append(">\r\n");
        sb.Append("MIME-Version: 1.0\r\n");
        sb.Append("Content-Type: text/plain; charset=utf-8\r\n");
        sb.Append("Content-Transfer-Encoding: base64\r\n");
        sb.Append("\r\n");
        string normalized = (body ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
        string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(normalized));
        for (int i = 0; i < b64.Length; i += 76)
            sb.Append(b64.AsSpan(i, Math.Min(76, b64.Length - i))).Append("\r\n");
        return sb.ToString();
    }

    internal static string FormatMailDate(DateTimeOffset date)
    {
        var offset = date.Offset;
        string sign = offset < TimeSpan.Zero ? "-" : "+";
        offset = offset.Duration();
        return date.ToString("ddd, dd MMM yyyy HH:mm:ss ", CultureInfo.InvariantCulture) +
               $"{sign}{offset.Hours:D2}{offset.Minutes:D2}";
    }

    /// <summary>Значение заголовка: ASCII как есть, иначе UTF-8 encoded-word кусками ≤75 символов.</summary>
    internal static string EncodeHeaderValue(string value)
    {
        if (value.All(c => c is >= ' ' and <= '~') && !value.Contains("=?"))
            return value;
        var words = new List<string>();
        var chunk = new StringBuilder();
        int chunkBytes = 0;
        for (int i = 0; i < value.Length; i++)
        {
            int len = char.IsHighSurrogate(value[i]) && i + 1 < value.Length ? 2 : 1;
            string piece = value.Substring(i, len);
            int bytes = Encoding.UTF8.GetByteCount(piece);
            if (chunkBytes + bytes > 45 && chunk.Length > 0) // 45 байт -> 60 символов base64 + обёртка = 72
            {
                words.Add(chunk.ToString());
                chunk.Clear();
                chunkBytes = 0;
            }
            chunk.Append(piece);
            chunkBytes += bytes;
            i += len - 1;
        }
        if (chunk.Length > 0) words.Add(chunk.ToString());
        return string.Join("\r\n ",
            words.Select(w => "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(w)) + "?="));
    }

    /// <summary>Дата из заголовка Date, иначе INTERNALDATE сервера; не распарсилось — DateTimeOffset.MinValue.</summary>
    internal static DateTimeOffset ParseMailDate(string? header, string? internalDate)
    {
        foreach (string? candidate in new[] { header, internalDate })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string s = Regex.Replace(candidate, @"\([^)]*\)", " "); // комментарии вида (MSK)
            s = Regex.Replace(s, @"\s+", " ").Trim();
            // именованные зоны -> числовые
            s = Regex.Replace(s, @"\b(GMT|UT|UTC|Z)$", "+0000", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\bMSK$", "+0300", RegexOptions.IgnoreCase);
            if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces, out var parsed))
                return parsed;
            // точные форматы: офсет +0300 приводим к +03:00 для zzz
            string withColon = Regex.Replace(s, @"([+-]\d{2})(\d{2})$", "$1:$2");
            string[] formats =
            [
                "ddd, dd MMM yyyy HH:mm:ss zzz", "ddd, d MMM yyyy HH:mm:ss zzz",
                "ddd, dd MMM yyyy HH:mm zzz", "dd-MMM-yyyy HH:mm:ss zzz",
                "d-MMM-yyyy HH:mm:ss zzz", "dd MMM yyyy HH:mm:ss zzz",
            ];
            if (DateTimeOffset.TryParseExact(withColon, formats, CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces, out parsed))
                return parsed;
        }
        return DateTimeOffset.MinValue;
    }

    // ---------- кодировки ----------

    // windows-1251, верхняя половина (0x80..0xFF): фолбэк, если провайдера кодовых страниц нет
    private const string Cp1251High =
        "\u0402\u0403\u201a\u0453\u201e\u2026\u2020\u2021\u20ac\u2030\u0409\u2039\u040a\u040c\u040b\u040f" +
        "\u0452\u2018\u2019\u201c\u201d\u2022\u2013\u2014\u0098\u2122\u0459\u203a\u045a\u045c\u045b\u045f" +
        "\u00a0\u040e\u045e\u0408\u00a4\u0490\u00a6\u00a7\u0401\u00a9\u0404\u00ab\u00ac\u00ad\u00ae\u0407" +
        "\u00b0\u00b1\u0406\u0456\u0491\u00b5\u00b6\u00b7\u0451\u2116\u0454\u00bb\u0458\u0405\u0455\u0457" +
        "\u0410\u0411\u0412\u0413\u0414\u0415\u0416\u0417\u0418\u0419\u041a\u041b\u041c\u041d\u041e\u041f" +
        "\u0420\u0421\u0422\u0423\u0424\u0425\u0426\u0427\u0428\u0429\u042a\u042b\u042c\u042d\u042e\u042f" +
        "\u0430\u0431\u0432\u0433\u0434\u0435\u0436\u0437\u0438\u0439\u043a\u043b\u043c\u043d\u043e\u043f" +
        "\u0440\u0441\u0442\u0443\u0444\u0445\u0446\u0447\u0448\u0449\u044a\u044b\u044c\u044d\u044e\u044f";

    internal static string DecodeBytes(byte[] bytes, string? charset)
    {
        string name = (charset ?? "").Trim().Trim('"').ToLowerInvariant();
        name = name switch
        {
            "" or "default" or "unknown" or "x-unknown" => "",
            "utf8" => "utf-8",
            "cp1251" or "windows1251" or "x-cp1251" or "1251" => "windows-1251",
            "koi8r" => "koi8-r",
            "latin1" => "iso-8859-1",
            "us-ascii" or "ascii" => "utf-8",
            _ => name,
        };
        if (name.Length == 0) return DecodeBytesSmart(bytes);
        if (name == "utf-8") return Encoding.UTF8.GetString(bytes);
        try
        {
            return Encoding.GetEncoding(name).GetString(bytes);
        }
        catch
        {
            return name switch
            {
                "windows-1251" => DecodeCp1251(bytes),
                "iso-8859-1" => Encoding.Latin1.GetString(bytes),
                _ => DecodeBytesSmart(bytes),
            };
        }
    }

    /// <summary>Charset не указан: строгий UTF-8, не вышло — windows-1251 (типичный сырой русский заголовок).</summary>
    internal static string DecodeBytesSmart(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch
        {
            return DecodeCp1251(bytes);
        }
    }

    private static string DecodeCp1251(byte[] bytes)
    {
        var chars = new char[bytes.Length];
        for (int i = 0; i < bytes.Length; i++)
            chars[i] = bytes[i] < 128 ? (char)bytes[i] : Cp1251High[bytes[i] - 128];
        return new string(chars);
    }

    // ---------- низкоуровневое ----------

    private static CancellationTokenSource LinkedTimeout(CancellationToken ct, int seconds)
    {
        var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromSeconds(seconds));
        return linked;
    }

    private static async Task WriteLineAsync(Stream stream, string line, CancellationToken token)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(line + "\r\n");
        await stream.WriteAsync(bytes, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    /// <summary>Буферизованный читатель строк поверх потока: IMAP/SMTP построчны, но литералы — сырые байты.</summary>
    private sealed class LineReader(Stream stream)
    {
        private readonly byte[] _buffer = new byte[8192];
        private int _pos;
        private int _len;

        private async ValueTask<bool> FillAsync(CancellationToken token)
        {
            _len = await stream.ReadAsync(_buffer, token).ConfigureAwait(false);
            _pos = 0;
            return _len > 0;
        }

        /// <summary>Строка без CRLF. Сервер закрыл соединение — MailException.</summary>
        public async Task<string> ReadLineAsync(CancellationToken token)
        {
            var bytes = new List<byte>();
            while (true)
            {
                if (_pos >= _len && !await FillAsync(token).ConfigureAwait(false))
                    throw new MailException("Почтовый сервер закрыл соединение.");
                int start = _pos;
                while (_pos < _len && _buffer[_pos] != (byte)'\n') _pos++;
                bytes.AddRange(_buffer.AsSpan(start, _pos - start).ToArray());
                if (_pos < _len) // нашли \n
                {
                    _pos++;
                    if (bytes.Count > 0 && bytes[^1] == (byte)'\r') bytes.RemoveAt(bytes.Count - 1);
                    return DecodeBytesSmart(bytes.ToArray());
                }
            }
        }

        public async Task<byte[]> ReadExactAsync(int count, CancellationToken token)
        {
            byte[] result = new byte[count];
            int done = 0;
            while (done < count)
            {
                if (_pos >= _len && !await FillAsync(token).ConfigureAwait(false))
                    throw new MailException("Почтовый сервер закрыл соединение посреди письма.");
                int take = Math.Min(count - done, _len - _pos);
                Array.Copy(_buffer, _pos, result, done, take);
                _pos += take;
                done += take;
            }
            return result;
        }
    }

    private void CloseSocket()
    {
        try { _stream?.Dispose(); } catch { /* уже закрыто */ }
        try { _tcp?.Dispose(); } catch { /* уже закрыто */ }
        _stream = null;
        _tcp = null;
        _reader = null;
        _account = null;
        _exists = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseSocket(); // без LOGOUT: Dispose не должен висеть на сети, сервер сам закроет сессию
        _gate.Dispose();
    }
}
