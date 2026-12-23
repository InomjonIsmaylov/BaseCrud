using System.Reflection;
using System.Reflection.Emit;
using BaseCrud.Expressions.Filter;

namespace BaseCrud.Tests;

public sealed class RegistrationTests
{
    [Fact]
    public async Task Scanning_the_same_assembly_again_in_one_process_is_allowed()
    {
        CustomFilters.EnsureRegistered();

        BaseCrudEntry.AddBaseCrudCore(
            [typeof(TranslationFilters).Assembly],
            new BaseCrudServiceOptions { Assemblies = [typeof(TranslationFilters).Assembly] });

        using var db = new TranslationDb();
        var result = await db.Service.GetAllAsync(
            new PrimeNg.PrimeTableMetaData
            {
                First = 0,
                Rows = 10,
                Filters = new() { ["ranked"] = new PrimeNg.FilterMetadata { Value = null, MatchMode = "rule" } }
            }, null);

        Assert.True(result.IsSuccess);
    }

    public sealed class Gadget;

    /// <summary>
    /// Does not implement <see cref="IFilterExpression{TEntity}"/> itself, so scanning the test assembly ignores it;
    /// emitted subclasses add the interface.
    /// </summary>
    public class GadgetFiltersBase
    {
        public virtual Func<FilterExpressions<Gadget>, FilterExpressions<Gadget>> FilterExpressions => filters => filters;
    }

    [Fact]
    public void Two_filter_expression_classes_for_one_entity_are_rejected()
    {
        CustomFilters.EnsureRegistered();

        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("DuplicateGadgetFilters"), AssemblyBuilderAccess.Run);
        ModuleBuilder module = assembly.DefineDynamicModule("DuplicateGadgetFilters");

        foreach (string name in new[] { "FirstGadgetFilters", "SecondGadgetFilters" })
        {
            TypeBuilder type = module.DefineType(
                name, TypeAttributes.Public | TypeAttributes.Sealed, typeof(GadgetFiltersBase),
                [typeof(IFilterExpression<Gadget>)]);
            type.DefineDefaultConstructor(MethodAttributes.Public);
            type.CreateType();
        }

        var exception = Assert.Throws<InvalidOperationException>(
            () => BaseCrudEntry.AddBaseCrudCore([assembly], BaseCrudEntry.Options));

        Assert.Contains($"is a second IFilterExpression<{nameof(Gadget)}>", exception.Message);
    }
}
