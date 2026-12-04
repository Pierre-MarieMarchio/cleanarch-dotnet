using System.Reflection;
using System.Reflection.Emit;
using AppTemplate.Application.Core.Common.Registration;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Core.UnitTests.Common.Registration;

public sealed class FeatureFolderTests
{
    [Theory]
    [InlineData("Acme.Application", "Services")]
    [InlineData("Acme.Features.Application", "Services")]
    [InlineData("Acme.Shop.Features.Application", "Services")]
    public void TheFolder_IsReadUnderTheAssemblysOwnFeatures_WhateverTheProjectIsNamed(string assembly, string folder) =>
        FeatureFolder.Of(TypeIn(assembly, $"{assembly}.Features.Notes.{folder}.NoteService")).ShouldBe(
            folder,
            "A project named with a Features segment of its own still registers its features: the folder is read "
            + "after the assembly's root namespace, never after the first Features in the name.");

    [Fact]
    public void FeaturesBelowTheAssemblysRoot_AreReadToo() =>
        FeatureFolder.Of(TypeIn("Acme.Features.Tests", "Acme.Features.Tests.Composition.Probes.Features.Notes.Services.NoteService"))
            .ShouldBe("Services");

    [Fact]
    public void ATypeOutsideItsAssemblysFeatures_HasNoFolder() =>
        FeatureFolder.Of(TypeIn("Acme.Features.Application", "Acme.Features.Application.Common.Ports.Clock")).ShouldBeNull();

    private static Type TypeIn(string assembly, string fullName) =>
        AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assembly), AssemblyBuilderAccess.Run)
            .DefineDynamicModule(assembly)
            .DefineType(fullName, TypeAttributes.Public | TypeAttributes.Sealed)
            .CreateType();
}
