using Iva.Application.Commands;
using Iva.Domain.Commands;

namespace Iva.Application.Tests;

public class CommandParserTests
{
    [Theory]
    [InlineData("Hesap Makinesi'ni aç")]
    [InlineData("hesap makinesini aç")]
    [InlineData("Hesap makinesini açar mısın?")]
    [InlineData("Lütfen hesap makinesini başlat")]
    [InlineData("hesap makinesi ac")]
    [InlineData("Hesap makinesi aç.")]
    [InlineData("HESAP MAKİNESİNİ AÇ")]
    [InlineData("Hesap makinesini açsın")]
    [InlineData("Hesap makinasını açabilir misin")]
    [InlineData(" Hesap makinesini aç lütfen.")]
    [InlineData("hesap makinesini acar misin")]
    public void Acik_uygulama_acma_komutu_taninir(string text)
    {
        var result = CommandParser.Parse(text);

        Assert.Equal(CommandKind.OpenApp, result.Kind);
        Assert.Equal(KnownApps.Calculator, result.Argument);
    }

    [Theory]
    [InlineData("Hesap Makinesi'ni nasıl açarım?")]
    [InlineData("Hesap makinesi neden açılmıyor?")]
    [InlineData("Hesap makinesi nedir?")]
    [InlineData("Bugün çok yoruldum, biraz konuşalım")]
    [InlineData("Not almak neden önemli?")]
    [InlineData("hesap makinesini nasil acarim")]
    public void Soru_ve_sohbet_cumleleri_komut_degildir(string text)
    {
        Assert.Equal(CommandKind.None, CommandParser.Parse(text).Kind);
    }

    [Theory]
    [InlineData("Hesap makinesi")]
    [InlineData("Hesap makinesi lazım")]
    public void Belirsiz_uygulama_istegi_onay_ister(string text)
    {
        Assert.Equal(CommandKind.ConfirmOpenApp, CommandParser.Parse(text).Kind);
    }

    [Theory]
    [InlineData("Not al, yarın kargoyu hazırla", "yarın kargoyu hazırla")]
    [InlineData("not al: Yarın Kargoyu hazırla", "Yarın Kargoyu hazırla")]
    [InlineData("Şunu not al yarın kargoyu hazırla", "yarın kargoyu hazırla")]
    [InlineData("sunu not al yarin kargoyu hazirla", "yarin kargoyu hazirla")]
    public void Not_alma_komutu_icerigi_korur(string text, string expected)
    {
        var result = CommandParser.Parse(text);

        Assert.Equal(CommandKind.AddNote, result.Kind);
        Assert.Equal(expected, result.Argument);
    }

    [Fact]
    public void Icerigi_olmayan_not_komutu_icerik_sorar()
    {
        Assert.Equal(CommandKind.AskNoteContent, CommandParser.Parse("Not al").Kind);
    }

    [Theory]
    [InlineData("Son notumu oku")]
    [InlineData("son notumu okur musun?")]
    [InlineData("Son notum neydi?")]
    [InlineData("son notumu soyler misin")]
    public void Son_notu_okuma_komutu_taninir(string text)
    {
        Assert.Equal(CommandKind.ReadLastNote, CommandParser.Parse(text).Kind);
    }

    [Fact]
    public void Son_notu_nasil_okurum_sorusu_komut_degildir()
    {
        Assert.Equal(CommandKind.None, CommandParser.Parse("Son notumu nasıl okurum?").Kind);
    }
}
