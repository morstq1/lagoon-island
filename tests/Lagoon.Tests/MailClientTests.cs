using System.Text;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>Почта: только чистые функции (сеть в тестах не трогаем).</summary>
public class MailClientTests
{
    // ---------- Guess: пресеты серверов ----------

    [Theory]
    [InlineData("user@gmail.com", "imap.gmail.com", 993, "smtp.gmail.com", 587, true)]
    [InlineData("user@yandex.ru", "imap.yandex.ru", 993, "smtp.yandex.ru", 465, false)]
    [InlineData("user@ya.ru", "imap.yandex.ru", 993, "smtp.yandex.ru", 465, false)]
    [InlineData("user@mail.ru", "imap.mail.ru", 993, "smtp.mail.ru", 465, false)]
    [InlineData("user@bk.ru", "imap.mail.ru", 993, "smtp.mail.ru", 465, false)]
    [InlineData("user@inbox.ru", "imap.mail.ru", 993, "smtp.mail.ru", 465, false)]
    [InlineData("user@list.ru", "imap.mail.ru", 993, "smtp.mail.ru", 465, false)]
    [InlineData("user@outlook.com", "outlook.office365.com", 993, "smtp.office365.com", 587, true)]
    [InlineData("user@hotmail.com", "outlook.office365.com", 993, "smtp.office365.com", 587, true)]
    [InlineData("user@icloud.com", "imap.mail.me.com", 993, "smtp.mail.me.com", 587, true)]
    public void GuessPresets(string email, string imap, int imapPort, string smtp, int smtpPort, bool startTls)
    {
        var acc = MailAccount.Guess(email);
        Assert.NotNull(acc);
        Assert.Equal(email, acc!.Email);
        Assert.Equal(imap, acc.ImapHost);
        Assert.Equal(imapPort, acc.ImapPort);
        Assert.Equal(smtp, acc.SmtpHost);
        Assert.Equal(smtpPort, acc.SmtpPort);
        Assert.Equal(startTls, acc.SmtpStartTls);
    }

    [Fact]
    public void GuessIsCaseInsensitiveAndTrims()
    {
        var acc = MailAccount.Guess("  User@GMail.COM ");
        Assert.NotNull(acc);
        Assert.Equal("imap.gmail.com", acc!.ImapHost);
    }

    [Theory]
    [InlineData("user@example.com")] // незнакомый домен — хосты вручную
    [InlineData("not-an-email")]
    [InlineData("@gmail.com")]
    [InlineData("user@")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("us er@gmail.com")]
    public void GuessUnknownOrInvalid(string email) => Assert.Null(MailAccount.Guess(email));

    [Fact]
    public void AccountDefaults()
    {
        var acc = new MailAccount();
        Assert.Equal(993, acc.ImapPort);
        Assert.Equal(587, acc.SmtpPort);
        Assert.True(acc.SmtpStartTls);
    }

    // ---------- DecodeHeader: encoded-word ----------

    [Theory]
    [InlineData("=?UTF-8?B?0J/RgNC40LLQtdGC?=", "Привет")]
    [InlineData("=?utf-8?q?=D0=9F=D1=80=D0=B8=D0=B2=D0=B5=D1=82?=", "Привет")]
    [InlineData("=?windows-1251?B?z/Do4uXy?=", "Привет")]
    [InlineData("=?windows-1251?Q?=CF=F0=E8=E2=E5=F2?=", "Привет")]
    [InlineData("=?UTF-8?B?0J/RgNC40LLQtdGCLCDQvNC40YAh?=", "Привет, мир!")]
    [InlineData("=?UTF-8?Q?Hello_World?=", "Hello World")] // '_' в Q — пробел
    [InlineData("Plain subject", "Plain subject")]
    [InlineData("", "")]
    public void DecodeHeaderWords(string raw, string expected) =>
        Assert.Equal(expected, MailClient.DecodeHeader(raw));

    [Fact]
    public void DecodeHeaderAdjacentWordsDropGap()
    {
        // пробел между соседними encoded-word по RFC 2047 не часть текста
        Assert.Equal("ПриветПривет",
            MailClient.DecodeHeader("=?UTF-8?B?0J/RgNC40LLQtdGC?= =?UTF-8?B?0J/RgNC40LLQtdGC?="));
    }

    [Fact]
    public void DecodeHeaderMixedPlainAndEncoded()
    {
        Assert.Equal("Re: Привет!",
            MailClient.DecodeHeader("Re: =?UTF-8?B?0J/RgNC40LLQtdGC?=!"));
        Assert.Equal("Иван <ivan@example.com>",
            MailClient.DecodeHeader("=?UTF-8?B?0JjQstCw0L0=?= <ivan@example.com>"));
    }

    [Fact]
    public void DecodeHeaderBrokenWordStaysAsIs()
    {
        Assert.Equal("=?UTF-8?B?!!!not-base64!!!?=",
            MailClient.DecodeHeader("=?UTF-8?B?!!!not-base64!!!?="));
    }

    // ---------- DecodeQuotedPrintable ----------

    [Theory]
    [InlineData("Hello, world!", "Hello, world!")]
    [InlineData("=D0=9F=D1=80=D0=B8=D0=B2=D0=B5=D1=82", "Привет")]
    [InlineData("soft=\r\nbreak", "softbreak")] // мягкий перенос
    [InlineData("soft=\nbreak", "softbreak")]
    [InlineData("a_b", "a_b")] // в теле письма '_' НЕ пробел
    [InlineData("100=25 sure", "100% sure")]
    [InlineData("trailing=", "trailing=")] // битый хвост не теряем
    public void QuotedPrintable(string raw, string expected) =>
        Assert.Equal(expected, MailClient.DecodeQuotedPrintable(raw));

    [Fact]
    public void QuotedPrintable1251()
    {
        byte[] bytes = MailClient.DecodeQuotedPrintableBytes("=CF=F0=E8=E2=E5=F2");
        Assert.Equal("Привет", MailClient.DecodeBytes(bytes, "windows-1251"));
    }

    // ---------- StripHtml ----------

    [Fact]
    public void StripHtmlBasics()
    {
        Assert.Equal("Привет\nмир", MailClient.StripHtml("<p>Привет</p><p>мир</p>"));
        Assert.Equal("строка\nвторая", MailClient.StripHtml("строка<br>вторая"));
        Assert.Equal("жирный текст", MailClient.StripHtml("<b>жирный</b> <i>текст</i>"));
        Assert.Equal("", MailClient.StripHtml(""));
        Assert.Equal("", MailClient.StripHtml(null));
    }

    [Fact]
    public void StripHtmlDropsScriptStyleAndDecodesEntities()
    {
        string html = "<html><head><title>Тема</title><style>p{color:red}</style></head>" +
                      "<body><script>alert(1)</script><p>Рыба &amp; мясо &lt;3&nbsp;руб</p></body></html>";
        Assert.Equal("Рыба & мясо <3 руб", MailClient.StripHtml(html));
    }

    [Fact]
    public void StripHtmlListAndNumericEntities()
    {
        Assert.Equal("• раз\n• два", MailClient.StripHtml("<ul><li>раз</li><li>два</li></ul>"));
        Assert.Equal("Привет", MailClient.StripHtml("&#1055;&#1088;&#1080;&#1074;&#1077;&#1090;"));
    }

    // ---------- ExtractText: MIME ----------

    private static byte[] Raw(string message) => Encoding.UTF8.GetBytes(message.Replace("\n", "\r\n"));

    [Fact]
    public void ExtractPlainBase64()
    {
        var msg = Raw(
            "From: a@example.com\nSubject: hi\nContent-Type: text/plain; charset=utf-8\n" +
            "Content-Transfer-Encoding: base64\n\nSGVsbG8sIHdvcmxkIQ==\n");
        Assert.Equal("Hello, world!", MailClient.ExtractText(msg));
    }

    [Fact]
    public void ExtractPlain1251QuotedPrintable()
    {
        var msg = Raw(
            "Content-Type: text/plain; charset=windows-1251\n" +
            "Content-Transfer-Encoding: quoted-printable\n\n=CF=F0=E8=E2=E5=F2, =EC=E8=F0!\n");
        Assert.Equal("Привет, мир!", MailClient.ExtractText(msg));
    }

    [Fact]
    public void ExtractMultipartPrefersPlainOverHtml()
    {
        var msg = Raw(
            "Content-Type: multipart/alternative; boundary=\"BOUND\"\n\n" +
            "--BOUND\nContent-Type: text/plain; charset=utf-8\n\nPlain version\n" +
            "--BOUND\nContent-Type: text/html; charset=utf-8\n\n<p>HTML version</p>\n" +
            "--BOUND--\n");
        Assert.Equal("Plain version", MailClient.ExtractText(msg));
    }

    [Fact]
    public void ExtractHtmlOnlyStripsTags()
    {
        var msg = Raw(
            "Content-Type: multipart/alternative; boundary=BOUND\n\n" +
            "--BOUND\nContent-Type: text/html; charset=utf-8\n\n<p>Только <b>HTML</b></p>\n" +
            "--BOUND--\n");
        Assert.Equal("Только HTML", MailClient.ExtractText(msg));
    }

    [Fact]
    public void ExtractNestedMultipartSkipsAttachment()
    {
        var msg = Raw(
            "Content-Type: multipart/mixed; boundary=OUTER\n\n" +
            "--OUTER\nContent-Type: multipart/alternative; boundary=INNER\n\n" +
            "--INNER\nContent-Type: text/plain; charset=utf-8\n\nТекст письма\n" +
            "--INNER\nContent-Type: text/html; charset=utf-8\n\n<p>Текст письма</p>\n" +
            "--INNER--\n" +
            "--OUTER\nContent-Type: application/octet-stream\nContent-Transfer-Encoding: base64\n\nAAECAw==\n" +
            "--OUTER--\n");
        Assert.Equal("Текст письма", MailClient.ExtractText(msg));
    }

    [Fact]
    public void ExtractNoContentTypeIsPlain()
    {
        var msg = Raw("From: a@example.com\nSubject: old\n\nСтарое письмо без MIME\n");
        Assert.Equal("Старое письмо без MIME", MailClient.ExtractText(msg));
    }

    // ---------- отправка: тема, заголовки, сборка письма ----------

    [Theory]
    [InlineData("Моя тема", "Исходная", "Моя тема")]
    [InlineData("", "Исходная", "Re: Исходная")]
    [InlineData("", "Re: Исходная", "Re: Исходная")] // без Re: Re:
    [InlineData("", "RE[2]: Исходная", "Re: Исходная")]
    [InlineData(null, null, "")]
    [InlineData("Тема\r\nBcc: evil@example.com", null, "Тема Bcc: evil@example.com")] // инъекция заголовка режется
    public void ResolveSubjectCases(string? subject, string? inReplyTo, string expected) =>
        Assert.Equal(expected, MailClient.ResolveSubject(subject, inReplyTo));

    [Fact]
    public void EncodeHeaderValueAsciiAndRussian()
    {
        Assert.Equal("Hello", MailClient.EncodeHeaderValue("Hello"));
        string encoded = MailClient.EncodeHeaderValue("Тема письма");
        Assert.Equal("=?UTF-8?B?0KLQtdC80LAg0L/QuNGB0YzQvNCw?=", encoded);
        Assert.Equal("Тема письма", MailClient.DecodeHeader(encoded)); // туда-обратно
    }

    [Fact]
    public void EncodeHeaderValueLongSubjectFolds()
    {
        string subject = string.Join(" ", Enumerable.Repeat("длинная тема письма", 12));
        string encoded = MailClient.EncodeHeaderValue(subject);
        foreach (string line in encoded.Split("\r\n"))
            Assert.True(line.Trim().Length <= 75, "encoded-word длиннее 75: " + line);
        Assert.Equal(subject, MailClient.DecodeHeader(encoded.Replace("\r\n ", " ")));
    }

    [Fact]
    public void BuildMessageShape()
    {
        var date = new DateTimeOffset(2026, 12, 15, 1, 31, 32, TimeSpan.FromHours(3));
        string msg = MailClient.BuildMessage("me@gmail.com", ["you@example.com"], "Тема письма", "Привет!\nВторая строка", date);
        Assert.Contains("From: me@gmail.com\r\n", msg);
        Assert.Contains("To: you@example.com\r\n", msg);
        Assert.Contains("Subject: =?UTF-8?B?0KLQtdC80LAg0L/QuNGB0YzQvNCw?=\r\n", msg);
        Assert.Contains("Date: Tue, 15 Dec 2026 01:31:32 +0300\r\n", msg);
        Assert.Contains("Content-Type: text/plain; charset=utf-8\r\n", msg);
        // тело — base64 и читается обратно нашим же парсером
        Assert.Equal("Привет!\nВторая строка", MailClient.ExtractText(Encoding.UTF8.GetBytes(msg)));
    }

    // ---------- даты ----------

    [Fact]
    public void ParseMailDateFormats()
    {
        var expected = new DateTimeOffset(2026, 12, 15, 1, 31, 32, TimeSpan.FromHours(3));
        Assert.Equal(expected, MailClient.ParseMailDate("Tue, 15 Dec 2026 01:31:32 +0300", null));
        Assert.Equal(expected, MailClient.ParseMailDate("Tue, 15 Dec 2026 01:31:32 +0300 (MSK)", null));
        Assert.Equal(expected, MailClient.ParseMailDate(null, "15-Dec-2026 01:31:32 +0300")); // INTERNALDATE
        Assert.Equal(expected, MailClient.ParseMailDate("garbage", "15-Dec-2026 01:31:32 +0300")); // фолбэк
        Assert.Equal(DateTimeOffset.MinValue, MailClient.ParseMailDate("garbage", null));
        Assert.Equal(DateTimeOffset.MinValue, MailClient.ParseMailDate(null, null));
    }

    [Fact]
    public void DecodeBytesCharsets()
    {
        Assert.Equal("Привет", MailClient.DecodeBytes(Convert.FromBase64String("z/Do4uXy"), "windows-1251"));
        Assert.Equal("Привет", MailClient.DecodeBytes(Convert.FromBase64String("0J/RgNC40LLQtdGC"), "utf-8"));
        Assert.Equal("Привет", MailClient.DecodeBytes(Convert.FromBase64String("z/Do4uXy"), null)); // не UTF-8 -> 1251
        Assert.Equal("Hello", MailClient.DecodeBytes(Encoding.ASCII.GetBytes("Hello"), "us-ascii"));
    }
}
