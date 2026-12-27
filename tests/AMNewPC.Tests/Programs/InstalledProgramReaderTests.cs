using AMNewPC.Core.Platform;
using AMNewPC.Core.Programs;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Programs;

public class InstalledProgramReaderTests
{
    private const string Key = InstalledProgramReader.UninstallKey;

    private readonly FakeRegistry _registry = new();

    private IReadOnlyList<InstalledProgram> Read() => new InstalledProgramReader(_registry, new MemoryLog()).Read();

    [Fact]
    public void Lists_64_bit_32_bit_and_this_accounts_programs()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "Firefox", ("DisplayName", "Mozilla Firefox"), ("Publisher", "Mozilla"), ("DisplayVersion", "146.0"));
        _registry.Add(RegistryRoot.LocalMachine, true, "{7-Zip}", ("DisplayName", "7-Zip 24.09"), ("Publisher", "Igor Pavlov"));
        _registry.Add(RegistryRoot.CurrentUser, false, "Spotify", ("DisplayName", "Spotify"), ("Publisher", "Spotify AB"));

        var programs = Read();

        Assert.Equal(["7-Zip 24.09", "Mozilla Firefox", "Spotify"], programs.Select(p => p.Name));
        Assert.Equal("146.0", programs.Single(p => p.Name == "Mozilla Firefox").Version);
        Assert.True(programs.Single(p => p.Name == "Spotify").JustThisAccount);
    }

    [Fact]
    public void Leaves_out_hidden_parts_and_Windows_updates_like_Settings_does()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "a", ("DisplayName", "Hidden part"), ("SystemComponent", 1));
        _registry.Add(RegistryRoot.LocalMachine, false, "b", ("DisplayName", "Office update"), ("ParentKeyName", "Office16"));
        _registry.Add(RegistryRoot.LocalMachine, false, "c", ("DisplayName", "Some hotfix"), ("ReleaseType", "Hotfix"));
        _registry.Add(RegistryRoot.LocalMachine, false, "d", ("DisplayName", "Security Update for Windows (KB5034441)"));
        _registry.Add(RegistryRoot.LocalMachine, false, "e", ("Publisher", "No name at all"));
        _registry.Add(RegistryRoot.LocalMachine, false, "f", ("DisplayName", "VLC media player"));

        Assert.Equal(["VLC media player"], Read().Select(p => p.Name));
    }

    [Fact]
    public void A_program_listed_twice_appears_once()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "x64", ("DisplayName", "Zoom Workplace"));
        _registry.Add(RegistryRoot.LocalMachine, true, "x86", ("DisplayName", "Zoom Workplace"), ("DisplayVersion", "6.3"));

        var zoom = Assert.Single(Read());
        Assert.Equal("6.3", zoom.Version);
    }

    [Theory]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.40.33810", ProgramKind.BehindTheScenes)]
    [InlineData("Microsoft .NET Runtime - 8.0.11 (x64)", ProgramKind.BehindTheScenes)]
    [InlineData("Microsoft Edge WebView2 Runtime", ProgramKind.BehindTheScenes)]
    [InlineData("Realtek High Definition Audio Driver", ProgramKind.Driver)]
    [InlineData("NVIDIA Graphics Driver 566.36", ProgramKind.Driver)]
    [InlineData("Intel(R) Chipset Device Software", ProgramKind.Driver)]
    [InlineData("Synaptics Pointing Device Driver", ProgramKind.Driver)]
    [InlineData("Google Chrome", ProgramKind.App)]
    [InlineData("Microsoft 365 - en-gb", ProgramKind.App)]
    [InlineData("Microsoft Edge", ProgramKind.App)]
    [InlineData("HP Smart", ProgramKind.App)]
    public void Sorts_programs_into_apps_drivers_and_behind_the_scenes_parts(string name, ProgramKind expected) =>
        Assert.Equal(expected, InstalledProgramReader.KindOf(name, null));

    [Fact]
    public void Apps_come_before_drivers_and_behind_the_scenes_parts()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "a", ("DisplayName", "Microsoft Visual C++ 2015-2022 Redistributable (x64)"));
        _registry.Add(RegistryRoot.LocalMachine, false, "b", ("DisplayName", "Realtek Audio Driver"));
        _registry.Add(RegistryRoot.LocalMachine, false, "c", ("DisplayName", "Zoom Workplace"));

        Assert.Equal([ProgramKind.App, ProgramKind.BehindTheScenes, ProgramKind.Driver], Read().Select(p => p.Kind));
    }

    private sealed class FakeRegistry : IRegistryReader
    {
        private readonly Dictionary<(RegistryRoot, bool, string), Dictionary<string, object>> _keys = [];

        public void Add(RegistryRoot root, bool use32Bit, string subKey, params (string Name, object Value)[] values) =>
            _keys[(root, use32Bit, $@"{Key}\{subKey}")] = values.ToDictionary(v => v.Name, v => v.Value);

        public object? GetValue(RegistryRoot root, string key, string name, bool use32BitView = false) =>
            _keys.TryGetValue((root, use32BitView, key), out var values) && values.TryGetValue(name, out var value) ? value : null;

        public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key, bool use32BitView = false) =>
            _keys.Keys.Where(k => k.Item1 == root && k.Item2 == use32BitView && k.Item3.StartsWith(key + @"\", StringComparison.Ordinal))
                .Select(k => k.Item3[(key.Length + 1)..])
                .ToList();

        public IReadOnlyList<string> GetValueNames(RegistryRoot root, string key, bool use32BitView = false) =>
            _keys.TryGetValue((root, use32BitView, key), out var values) ? values.Keys.ToList() : [];
    }
}
