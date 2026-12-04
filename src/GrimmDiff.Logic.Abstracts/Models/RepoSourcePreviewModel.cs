namespace GrimmDiff.Logic.Abstracts.Models;

public sealed record RepoSourcePreviewModel(string Path, string Text, int FirstLine, int TargetLine,
    bool IsExcerpt);
