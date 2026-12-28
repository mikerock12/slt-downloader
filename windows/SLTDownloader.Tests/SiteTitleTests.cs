using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class SiteTitleTests
{
    [Fact]
    public void PreservaTituloSemAdicionarId()
    {
        const string title = "Canção de Verão — Você & Eu (Ao Vivo) 🎵 _ #1";
        Assert.Equal(title + ".mp3", SiteTitle.FileName(title, "mp3"));
        Assert.Equal(title + " (2).mp4", SiteTitle.FileName(title, "mp4", 2));
        Assert.Equal(title, SiteTitle.Original(title + " (1)", "html5", "index-1"));
        Assert.Equal(title + " (1)", SiteTitle.Original(title + " (1)", "youtube", "index-1"));
        Assert.Equal(title + " (1)", SiteTitle.Original(title + " (1) (1)", "html5", "index-1"));
        var args = YtDlpArgs.Build(DownloadMode.Video, "https://example.org", @"C:\100% música", "plugins");
        Assert.DoesNotContain("--restrict-filenames", args);
        Assert.Contains("before_dl:[%(title)j,%(extractor)j,%(id)j]", args);
        Assert.Contains(@"C:\100%% música\title.json", args);
    }

    [Fact]
    public void TituloNaoPodeMudarAPastaOuQuebrarUnicode()
    {
        Assert.Equal("A： B／C？.m4a", SiteTitle.FileName("A: B/C?", "m4a"));
        Assert.NotEqual("CON.mp3", SiteTitle.FileName("CON", "mp3"));
        var name = SiteTitle.FileName(new string('a', 250) + "😀", "mp3");
        Assert.Equal(new string('a', 250) + ".mp3", name);
        Assert.Equal("..＼..／faixa.mp3", SiteTitle.FileName(@"..\../faixa", "mp3"));
    }

    [Fact]
    public void SalvaNoDestinoSemSobrescrever()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var original = Path.Combine(dir.FullName, "Título.mp3");
            var source = Path.Combine(dir.FullName, "result.mp3");
            File.WriteAllText(original, "original");
            File.WriteAllText(source, "novo");
            var saved = SiteTitle.Save(source, dir.FullName, "Título", "mp3");
            Assert.Equal(Path.Combine(dir.FullName, "Título (2).mp3"), saved);
            Assert.Equal("original", File.ReadAllText(original));
            Assert.Equal("novo", File.ReadAllText(saved));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ComparaVersoesPorNumero()
    {
        Assert.True(AppUpdate.Parse("v1.10.0") > AppUpdate.Parse("1.9.9"));
        Assert.Equal(AppUpdate.Parse("1.2.0"), AppUpdate.Parse("v1.2.0"));
        Assert.Throws<InvalidDataException>(() => AppUpdate.Parse("v1.2.1-beta"));
    }
}
