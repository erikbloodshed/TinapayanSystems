using System.Net;
using System.Text;
using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Infrastructure.Rms;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Rms;

/// <summary>
/// The client against answers written as TinapayanRMS's Recipe API writes them (its RecipeApiTests check that side), and
/// against an address where nothing listens. No database.
/// </summary>
public class RmsRecipeClientTests
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    [Test]
    public async Task It_asks_at_the_address_in_settings_with_the_key_and_reads_the_answer()
    {
        HttpRequestMessage? asked = null;
        var client = Client(new RmsSettings("http://office-pc:5290/", "s3cret"), request =>
        {
            asked = request;
            return Json(HttpStatusCode.OK, """
                [{"mix":{"id":7,"name":"Pandesal Dough","roleId":1,"role":"Dough","roleSortOrder":2,"batchWeight":1500.0000,"ownerProduct":null},
                  "lines":[{"ingredientId":1,"ingredient":"Flour","grams":1000.0000,"isFormulaBase":true}]}]
                """);
        });

        var mix = (await client.GetMixDetailsAsync(Cancellation)).Single();

        asked!.RequestUri.Should().Be(new Uri("http://office-pc:5290/api/v1/mixes/details"));
        asked.Headers.GetValues(RmsRecipeClient.ApiKeyHeader).Should().Equal("s3cret");
        mix.Mix.Name.Should().Be("Pandesal Dough");
        mix.Lines.Should().Equal(new RmsMixLine(1, "Flour", 1000m, true));
    }

    [Test]
    public async Task A_products_recipe_comes_with_its_sections_lines_and_add_ins()
    {
        Uri? asked = null;
        var client = Client(RmsSettings.Default, request =>
        {
            asked = request.RequestUri;
            return Json(HttpStatusCode.OK, """
                [{"productId":46,"quantityRequired":8,"components":[],
                  "sections":[{"subAssemblyId":7,"sectionName":"Dough","linkedName":"Sweet Dough","role":"Dough","authoredField":"WeightPerPiece","authoredValue":40.0000,
                               "lines":[{"ingredientId":1,"ingredient":"Flour","grams":1000.0000}],
                               "addIns":[{"ingredientId":9,"ingredient":"Ube Flavour","grams":15.0000}]}]}]
                """);
        });

        var recipes = await client.GetProductRecipesAsync(Cancellation);

        asked.Should().Be(new Uri("http://localhost:5290/api/v1/products/recipes"));
        var recipe = recipes.Should().ContainSingle().Subject;
        recipe.QuantityRequired.Should().Be(8);
        var section = recipe.Sections.Should().ContainSingle().Subject;
        section.Should().Match<RmsSection>(s => s.LinkedName == "Sweet Dough" && s.AuthoredField == "WeightPerPiece" && s.AuthoredValue == 40m);
        section.Lines.Should().Equal(new RmsPlanLine(1, "Flour", 1000m));
        section.AddIns.Should().Equal(new RmsPlanLine(9, "Ube Flavour", 15m));
    }

    [Test]
    public async Task The_boms_and_an_ingredients_planning_fields_are_read()
    {
        var client = Client(RmsSettings.Default, request => request.RequestUri!.AbsolutePath.EndsWith("/boms", StringComparison.Ordinal)
            ? Json(HttpStatusCode.OK, """[{"ingredientId":50,"componentIngredientId":3,"grams":300.0000,"isAddIn":false}]""")
            : Json(HttpStatusCode.OK, """
                [{"id":50,"name":"Custard","categoryId":4,"category":"In-House","source":"Made","weightLossPercent":10.0,"linkedToId":null,"weightSharePercent":null,"subAssemblyId":9}]
                """));

        var boms = await client.GetBomsAsync(Cancellation);
        var ingredients = await client.GetIngredientsAsync(Cancellation);

        boms.Should().Equal(new RmsBomLine(50, 3, 300m, false));
        ingredients.Should().Equal(new RmsIngredient(50, "Custard", 4, "In-House", "Made", 10m, null, null, 9));
    }

    [Test]
    public async Task The_materials_come_with_their_unit_cost_and_what_they_are_bought_in()
    {
        var client = Client(RmsSettings.Default, _ => Json(HttpStatusCode.OK, """
            [{"id":7,"name":"Bread Flour","type":"Ingredient","unit":"g","costPerBaseUnit":0.0520,"buyUnit":"sack","baseUnitsPerBuyUnit":25000,"buyUnitPrice":1300.00}]
            """));

        var materials = await client.GetMaterialsAsync(Cancellation);

        materials.Should().Equal(new RmsMaterial(7, "Bread Flour", "Ingredient", "g", 0.052m, "sack", 25000m, 1300m));
    }

    [Test]
    public async Task A_refusal_comes_back_in_RMSs_own_words()
    {
        var client = Client(RmsSettings.Default, _ => Json(HttpStatusCode.BadRequest, """{"error":"Give at least one product to make."}"""));

        var refused = () => client.GetProductsAsync(Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage("Give at least one product to make.");
    }

    [Test]
    public async Task A_key_RMS_doesnt_take_says_to_check_it()
    {
        var client = Client(RmsSettings.Default, _ => Json(HttpStatusCode.Unauthorized, """{"error":"Send the Recipe API's key in the X-Api-Key header."}"""));

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<RmsUnavailableException>().WithMessage("TinapayanRMS didn't accept the key.*");
    }

    [Test]
    public async Task Something_else_answering_at_the_address_is_said_to_be_not_the_Recipe_API()
    {
        var client = Client(RmsSettings.Default, _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>router</html>", Encoding.UTF8, "text/html") });

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<RmsUnavailableException>().WithMessage("What answered at http://localhost:5290 isn't TinapayanRMS's Recipe API.*");
    }

    [Test]
    public async Task An_address_that_isnt_a_web_address_is_refused_before_anything_is_sent()
    {
        var client = Client(new RmsSettings("office pc", null), _ => throw new InvalidOperationException("Nothing should be sent."));

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage("\"office pc\" isn't a web address.*");
    }

    [Test]
    public async Task An_address_where_nothing_listens_says_to_check_RMS_is_running()
    {
        // Port 1 on this PC: nothing listens there, so the connection is refused at once.
        using var http = new HttpClient();
        var client = new RmsRecipeClient(http, ViewStateWith(new RmsSettings("http://127.0.0.1:1", null)));

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<RmsUnavailableException>().WithMessage("Couldn't reach TinapayanRMS at http://127.0.0.1:1.*");
    }

    private static RmsRecipeClient Client(RmsSettings settings, Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new HttpClient(new AnsweringHandler(answer)), ViewStateWith(settings));

    /// <summary>A view state holding <paramref name="settings"/>, as Settings → Recipe API keeps them.</summary>
    private static InMemoryViewStateStore ViewStateWith(RmsSettings settings)
    {
        var viewState = new InMemoryViewStateStore();
        settings.WriteTo(viewState);
        return viewState;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Answers each request as the Recipe API would, without a server: the HTTP boundary, and nothing past it.</summary>
    private sealed class AnsweringHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
