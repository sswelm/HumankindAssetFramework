using System;
using System.Linq;
using System.Reflection;
using Xunit;

/// <summary>HafNativeKernels.Available is one switch for the whole process, and a test that compares a native kernel with its
/// managed twin flips it. What another test computes in that moment comes from the other twin: the same pixels, but other PNG
/// bytes, as the two compressors differ. Until 2027-01-01 the flipping tests shared a collection, which kept them from each other and
/// not from the rest: FbxConvertTests, which compares written files, failed now and then in a push and in CI. They now run with
/// every other test stopped. A test that flips the switch belongs in this collection; one that only reads it does not.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class NativeKernelsSwitch
{
    public const string Name = "native kernels switch";
}

public class NativeKernelsSwitchTests
{
    // Read from the compiled tests: every method that stores into the switch (stsfld and the field's token).
    [Fact]
    public void Every_test_that_flips_the_switch_runs_with_the_others_stopped()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var flag = typeof(HafNativeKernels).GetField(nameof(HafNativeKernels.Available));
        int token = flag.MetadataToken;
        bool Stores(MethodBase m)
        {
            var il = m.GetMethodBody()?.GetILAsByteArray(); if (il == null) return false;
            for (int i = 0; i + 5 <= il.Length; i++) if (il[i] == 0x80 && BitConverter.ToInt32(il, i + 1) == token) return true;
            return false;
        }
        var flipping = typeof(NativeKernelsSwitchTests).Assembly.GetTypes().Where(t => t != typeof(HafNativeKernels))
            .Where(t => t.GetMethods(all).Cast<MethodBase>().Concat(t.GetConstructors(all)).Any(Stores)).ToList();
        Assert.Contains(typeof(NativeKernelsTests), flipping);   // the search finds what is known to flip it
        Assert.Contains(typeof(GlbFuseTests.KernelSwitch), flipping);

        // a lambda's code is in a nested class of its own: the collection is asked of the class around it too
        bool Alone(Type t) => t != null && (CustomAttributeData.GetCustomAttributes(t).Any(a => a.AttributeType == typeof(CollectionAttribute)
            && (string)a.ConstructorArguments[0].Value == NativeKernelsSwitch.Name) || Alone(t.DeclaringType));
        Assert.Equal("", string.Join(", ", flipping.Where(t => !Alone(t)).Select(t => t.FullName)));

        var definition = CustomAttributeData.GetCustomAttributes(typeof(NativeKernelsSwitch)).Single(a => a.AttributeType == typeof(CollectionDefinitionAttribute));
        Assert.Contains(definition.NamedArguments, a => a.MemberName == nameof(CollectionDefinitionAttribute.DisableParallelization) && true.Equals(a.TypedValue.Value));
    }
}
