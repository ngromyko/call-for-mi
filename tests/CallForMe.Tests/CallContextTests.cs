using System.Text;
using CallForMe.Api.Services;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace CallForMe.Tests;

public class CallContextTests
{
    [Fact]
    public void A_pdf_gives_its_text()
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        page.AddText("Order number 4471, delivery on Friday", 12, new UglyToad.PdfPig.Core.PdfPoint(25, 700), font);

        var (text, truncated) = CallContext.Extract(builder.Build(), "letter.pdf");

        Assert.Contains("4471", text);
        Assert.Contains("Friday", text);
        Assert.False(truncated);
    }

    [Fact]
    public void A_text_file_is_cleaned_and_cut()
    {
        var long_ = "Line\u0007 one\r\n\r\n\r\n\r\nLine two " + new string('x', CallContext.MaxChars);
        var (text, truncated) = CallContext.Extract(Encoding.UTF8.GetBytes(long_), "notes.txt");

        Assert.True(truncated);
        Assert.Equal(CallContext.MaxChars, text.Length);
        Assert.StartsWith("Line one\n\nLine two", text);
    }

    [Fact]
    public void Only_known_file_types_are_read()
    {
        Assert.True(CallContext.IsSupported("a.PDF"));
        Assert.True(CallContext.IsSupported("b.md"));
        Assert.False(CallContext.IsSupported("c.exe"));
        Assert.False(CallContext.IsSupported("d.docx"));
        Assert.Null(CallContext.Clean("   \n "));
    }
}
