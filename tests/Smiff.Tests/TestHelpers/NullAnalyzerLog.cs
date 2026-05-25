using Smiff.Core;

namespace Smiff.Tests.TestHelpers;

public sealed class NullAnalyzerLog : IAnalyzerLog
{
    public void Info(string msg) { }
    public void Warn(string msg) { }
}
