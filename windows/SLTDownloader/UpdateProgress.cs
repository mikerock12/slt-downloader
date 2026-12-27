namespace SLTDownloader;

internal readonly record struct UpdateProgress(double Percent, TimeSpan? Eta, string Message, bool Done, bool Ok);
