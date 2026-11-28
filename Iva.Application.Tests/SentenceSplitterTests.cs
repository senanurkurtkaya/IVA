using System.Text;
using Iva.Application.Services;

namespace Iva.Application.Tests;

public class SentenceSplitterTests
{
    [Fact]
    public void Tamamlanan_cumleler_ayrilir_kalan_bekler()
    {
        var buffer = new StringBuilder("Çok yorgun görünüyorsun. Bugün neler yaptın? Belki");

        var sentences = SentenceSplitter.TakeComplete(buffer);

        Assert.Equal(new[] { "Çok yorgun görünüyorsun.", "Bugün neler yaptın?" }, sentences);
        Assert.Equal(" Belki", buffer.ToString());
    }

    [Fact]
    public void Kisa_parca_sonraki_cumleyle_birlesir()
    {
        var buffer = new StringBuilder("Evet. Hesap Makinesi'ni açtım. ");

        var sentences = SentenceSplitter.TakeComplete(buffer);

        Assert.Equal(new[] { "Evet. Hesap Makinesi'ni açtım." }, sentences);
    }

    [Fact]
    public void Nokta_sonrasi_bosluk_yoksa_bolunmez()
    {
        var buffer = new StringBuilder("Saat 3.5 gibi");

        Assert.Empty(SentenceSplitter.TakeComplete(buffer));
    }
}
