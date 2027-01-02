namespace EquityFlow.Tests;

public sealed class DriveInterruptionTests
{
    [Fact]
    public void EmptyMarkerSurvivesRestartAndOnlyClearRemovesIt()
    {
        var root = Directory.CreateTempSubdirectory("EquityFlow-Interruption-");
        try
        {
            var folder = Path.Combine(root.FullName, "profile");
            var current = new DriveInterruption(folder);
            Assert.False(current.Unconfirmed);
            current.Clear();
            Assert.False(Directory.Exists(folder));
            current.Mark();
            current.Mark();
            var flag = Assert.Single(new DirectoryInfo(folder).GetFiles());
            Assert.Equal(0L, flag.Length);

            var restarted = new DriveInterruption(folder);
            Assert.True(restarted.Unconfirmed);
            string unrelated = Path.Combine(folder, "other.flag");
            File.WriteAllText(unrelated, "synthetic");
            restarted.Clear();
            restarted.Clear();
            Assert.False(current.Unconfirmed);
            Assert.Equal("synthetic", File.ReadAllText(unrelated));
            Assert.Single(Directory.GetFiles(folder));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void ProfilesAreIndependentAndWriteErrorsAreReported()
    {
        var root = Directory.CreateTempSubdirectory("EquityFlow-Interruption-");
        try
        {
            var first = new DriveInterruption(Path.Combine(root.FullName, "first"));
            var second = new DriveInterruption(Path.Combine(root.FullName, "second"));
            first.Mark();
            Assert.False(second.Unconfirmed);
            second.Clear();
            Assert.True(first.Unconfirmed);
            string blocked = Path.Combine(root.FullName, "blocked");
            File.WriteAllText(blocked, "synthetic");
            Assert.ThrowsAny<IOException>(() => new DriveInterruption(blocked).Mark());
            Assert.Equal("synthetic", File.ReadAllText(blocked));
        }
        finally { root.Delete(true); }
    }
}
