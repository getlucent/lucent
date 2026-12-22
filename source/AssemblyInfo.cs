[assembly:System.Reflection.AssemblyTitle("Lucent")]
[assembly:System.Reflection.AssemblyProduct("Lucent")]
[assembly:System.Reflection.AssemblyVersion("1.1226.2.8")]
// Public release name. AssemblyVersion stays monotonic for existing signed feeds.
[assembly:System.Reflection.AssemblyFileVersion("1.0.2.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("1.0.2")]
// The test build number: each snapshot is packaged into a folder lucentsnapshot-N with this N, and About shows it.
#if !LUCENT_STABLE
[assembly:System.Reflection.AssemblyMetadata("Snapshot","22")]
#endif
[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("lucent.tests")]
[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("lucent.focus-tests")]

























