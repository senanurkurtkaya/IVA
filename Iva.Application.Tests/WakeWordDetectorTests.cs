using Iva.Application.Commands;

namespace Iva.Application.Tests;

public class WakeWordDetectorTests
{
    [Theory]
    [InlineData("IVA, hesap makinesini aç.", "hesap makinesini aç.")]
    [InlineData(" İva hesap makinesini aç", "hesap makinesini aç")]
    [InlineData("Iva, not al, yarın kargoyu hazırla", "not al, yarın kargoyu hazırla")]
    [InlineData("Hey IVA, bugün çok yoruldum", "bugün çok yoruldum")]
    [InlineData("Eva, son notumu oku", "son notumu oku")]
    [InlineData("İVA.", "")]
    [InlineData("Ivaa", "")]
    [InlineData("Tv'a bugün nasılsın?", "bugün nasılsın?")]
    [InlineData("Ayva, hesap makinesini aç", "hesap makinesini aç")]
    [InlineData("Diva son notumu oku", "son notumu oku")]
    [InlineData("Ewa, nasılsın?", "nasılsın?")]
    [InlineData("İvo nasılsın", "nasılsın")]
    public void Uyandirma_kelimesi_algilanir_ve_cikarilir(string text, string expected)
    {
        Assert.True(WakeWordDetector.TryStrip(text, out var rest));
        Assert.Equal(expected, rest);
    }

    [Theory]
    [InlineData("Hesap makinesini aç")]
    [InlineData("Ivan bugün geldi mi?")]
    [InlineData("Evan nerede")]
    [InlineData("Bugün IVA ile konuştum")]
    [InlineData("Vazgeç")]
    [InlineData("İyi misin?")]
    [InlineData("Ve sonra eve gittim")]
    [InlineData("")]
    public void Uyandirma_kelimesi_yoksa_yok_sayilir(string text)
    {
        Assert.False(WakeWordDetector.TryStrip(text, out _));
    }
}
