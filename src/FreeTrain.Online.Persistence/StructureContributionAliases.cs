using System.Globalization;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

internal static class StructureContributionAliases
{
    private static readonly Dictionary<string, string> children = CreateAliases();

    // Contributions that got a new ID and are not GenericStructure children. Every pair has the same
    // artwork, footprint and height.
    private static readonly Dictionary<string, string> replacements = new(StringComparer.Ordinal)
    {
        // Ayase's もっと橋脚, bundled with ExAV 0.2 to 0.7.1. ExAV 0.8 replaced it with Itchy's
        // もっともっと橋脚, which has the same four sprites under new IDs (RESOLVE-F05).
        ["{8FC8DE03-C9FD-4154-B097-0165ADC2C849}"] = "{98619BD4-46C3-4B91-85FE-11147914F2A5}-A", // brick
        ["{556E9EC4-5751-43DA-8F08-A1484E233811}"] = "{98619BD4-46C3-4B91-85FE-11147914F2A5}-B",
        ["{8A245079-053D-4A9E-AC8B-43292512BBD3}"] = "{98619BD4-46C3-4B91-85FF-11147914F2A5}-A", // concrete
        ["{CBCF4E66-6BA3-4A06-95A0-161E6C95F7EB}"] = "{98619BD4-46C3-4B91-85FF-11147914F2A5}-B",
    };

    public static string? GeneratedChild(string id) => children.GetValueOrDefault(id);

    public static string? Replacement(string id) => replacements.GetValueOrDefault(id);

    /// <summary>The installed child that took over a saved building reference: in the reference's own pack
    /// (AdditionalPluginSet converts its plugins in place), else in another of <paramref name="packs"/>
    /// (a building since ported to the bundled pack). Null when the ID has no alias or no child is installed.</summary>
    public static DefinitionReference? InstalledChild(DefinitionReference saved, IEnumerable<string> packs, Func<DefinitionReference, bool> installed) =>
        saved.ContributionId == saved.RecipeId && GeneratedChild(saved.ContributionId) is { } child
            ? packs.Prepend(saved.PackId).Select(pack => new DefinitionReference(pack, child, child)).FirstOrDefault(installed)
            : null;

    private static Dictionary<string, string> CreateAliases()
    {
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);

        void Add(string parent, int sprites, params string[] oldIds)
        {
            // AdditionalPluginSet and the bundled selector use the same color and sprite order.
            for (var index = 0; index < oldIds.Length; index++)
            {
                var suffix = string.Create(CultureInfo.InvariantCulture, $"-{index / sprites}:{index % sprites}");
                var child = parent + suffix;
                aliases.Add(oldIds[index], child);
                aliases.Add(parent + "-gs" + suffix, child);
            }
        }

        // AdditionalPluginSet's gs.convert.* plugins replace their excluded originals. Each converted
        // selector has its own ID; the old IDs follow its colors, then its sprites. Every pair has the
        // same artwork, footprint and height, which the legacy import checks.
        void AddConverted(string parent, int sprites, params string[] oldIds)
        {
            for (var index = 0; index < oldIds.Length; index++)
                aliases.Add(oldIds[index], string.Create(CultureInfo.InvariantCulture, $"{parent}-{index / sprites}:{index % sprites}"));
        }

        // Single-variant conversions keep their old contribution ID as the selector.
        foreach (var parent in new[]
        {
            "{BC43CE38-601A-42c7-992A-6049CCD29B94}",
            "{2C3ED0DA-FBA1-4586-9691-67DC93B851C9}",
            "{9F3E82AD-2A49-4aef-954C-E872F535B3D8}",
            "{27D6D0C0-2B1A-4494-9257-14C208168075}",
            "{628C6F59-9B1A-48a8-8815-48AC0D15765E}",
            "{DD8340A1-BD1A-4E2E-B42D-F162D6D6CE65}",
            "{22532C5A-CE0B-4C4D-9DC8-C7FC7C5A3FE5}",
            "{15D9C4FA-0F6E-4915-B19F-CDBB19C29AB4}",
            "{FA1FDEDE-6E4E-48F2-A45C-DFEA3979D1D3}",
            "{0C468024-EB7E-44BE-8026-326FC3F09539}",
            "{924FBFF1-69E4-49C6-9067-86D915638A9A}",
            "{26601128-3116-4EFA-AB8E-233BC566D031}",
            "{91857E01-6499-40CE-8825-6D52247F80C9}",
            "{4A00A798-AC00-437e-A888-D89BA53AE521}",
            "{8CA77980-AF45-4ee6-9835-05AE2265DE02}",
            "{B33B8F45-ABEE-4c88-AD85-F37B06D1C0FB}",
            "{042F75D2-0C64-4e42-8A94-1F0245304F8B}",
            "{A39D0D3D-DEE7-4492-9EBC-678D331F3A52}",
            "{ABD65D7D-DBFB-41A1-838C-F633CE2BF928}",
            "{AD743C11-C9A9-4E76-AD68-178CFA9F6E3E}",
            "{9ECE312F-DB6A-415a-880A-E62FCE9AEB00}",
            "{87F5416D-BEC0-4712-A6CB-B8E3E77EBB83}",
            "{01C78302-65B7-473B-9426-A1BAB8F413BB}",
            "{487900B6-EBCA-4c98-9E28-194050E9706D}",
            "{D6DED1EF-FA6F-4734-A4CA-46D217A1EC1F}",
            "{DD1224B9-2F1A-4c25-9E65-4E604F3342C7}",
            "{19F42929-9606-4cfb-A2F0-EFE323487DC6}",
            "{3D8FA264-BE4A-4a4f-97E6-950779C89599}",
            "{8B0106A0-64A4-4680-B258-232B1A5E0B0E}",
            "{982E924F-BA22-4ace-A71C-4523719A8444}",
            "{F193C000-DFEB-4588-B658-D11CD80C39D5}",
            "{594D6A74-2678-4a35-9FE6-E2FFA90C207A}",
            "{C6ECBE6F-7034-4d94-8F00-E89BAF06D3A2}",
            "{AD825AF4-A4C9-438a-8F0C-B2DD581F2192}",
            "{235CBE6F-7AD4-4334-8FFB-E54B2F0643A2}",
            "{B83A15E9-9284-4569-A1BF-266DF9B1560A}",
            "{8CE18936-7C28-4a91-8B40-9CCED1F48968}",
            "{551BB418-4604-4fca-88AC-5F71068FE04A}",
            "{8BC1629A-BD98-462c-985A-CCD03F1B8C22}",
            "{72AF542C-3251-43ad-9094-43E6FDDE9420}",
            "{8361A9CC-DC1D-4432-8E21-7FB3564FA5CF}",
            "{9DEDC549-A1A8-4a14-A7A5-D18F388BE975}",
            "{D6DE0AED-AECF-4d7f-8455-488016997FFF}",
        })
            Add(parent, 1, parent);

        // These selectors consolidate several formerly independent bundled contributions.
        // Farmhouses
        Add("{7775E0B1-AF3E-46A4-A0E6-06AF87989A7E}", 2,
            "{7775E0B1-AF3E-46A4-A0E6-06AF87989A7E}",
            "{B7C82C4E-015A-407D-9F10-5D198384B702}");
        Add("{01799382-3860-4BF6-BE11-F2E40DA093E7}", 2,
            "{01799382-3860-4BF6-BE11-F2E40DA093E7}",
            "{F7043E4A-402D-43D1-8732-C30F52979B08}");
        Add("{95F5EF63-1B4D-4EE3-8BF3-4BD5B7AC5311}", 4,
            "{95F5EF63-1B4D-4EE3-8BF3-4BD5B7AC5311}",
            "{D6454FB2-A717-4862-A1B2-1A5113D686E0}",
            "{238A1579-28EB-45FF-ADEC-71D65C067435}",
            "{1D84E1CA-E46A-4E1D-952E-071DB6AAFD39}");
        Add("{D730EC7C-97BD-471D-A4C1-BB2CCD17EAE7}", 4,
            "{D730EC7C-97BD-471D-A4C1-BB2CCD17EAE7}",
            "{DC418AA8-1D26-4B85-92DD-22938607D708}",
            "{28548323-07D9-476F-8B91-99F033FE117F}",
            "{8D849B40-605F-4807-AB0C-5708CFA8D682}");

        // Ayase port facilities and warehouses
        Add("{DBE8EACF-C94D-4e02-AA29-43AC34F96AC9}", 2,
            "{DBE8EACF-C94D-4e02-AA29-43AC34F96AC9}",
            "{24146DB8-A1CB-4355-8B26-705F2FB885D7}");
        Add("{B32B765C-C74C-4BD9-84C6-E75A3E6DFC27}", 2,
            "{B32B765C-C74C-4BD9-84C6-E75A3E6DFC27}",
            "{82B5ED65-8576-4494-BCD2-E2B9233FD787}");
        Add("{E0F69A4B-A3EE-4605-8987-7E63737EA481}", 2,
            "{E0F69A4B-A3EE-4605-8987-7E63737EA481}",
            "{472DCA58-DE17-487C-BD22-BEACFBBC8C0B}");
        Add("{32D21DEE-99A5-414F-BAF7-6BBD705A7485}", 2,
            "{32D21DEE-99A5-414F-BAF7-6BBD705A7485}",
            "{6DFD12E5-505C-43CA-9E07-23D737D408FB}");
        Add("{29D7FEFA-2491-4ED0-8479-596FD805ED03}", 2,
            "{29D7FEFA-2491-4ED0-8479-596FD805ED03}",
            "{76EA313D-CA8B-4C93-94FF-3452054615D4}");
        Add("{D7A9451D-6EAB-4A50-8B4F-F1F30764C105}", 2,
            "{D7A9451D-6EAB-4A50-8B4F-F1F30764C105}",
            "{B7E5EE5A-0F6F-463B-ABFF-6968EE9F655D}");

        // C477 offices
        Add("{B99FA2F7-F138-46a1-99F7-34AE23A157F6}", 2,
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-0",
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-1",
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-2",
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-3",
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-4",
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-5",
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-6",
            "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-7");
        Add("{442C7E12-A3BA-4c25-9129-C3803EA760BC}", 4,
            "{442C7E12-A3BA-4c25-9129-C3803EA760BC}",
            "{8495D468-B2EF-4816-9C2A-67D8D68FCBDA}",
            "{1E3FC997-DD98-4b47-82E0-D1C5914B9537}",
            "{615FF4AA-898E-466f-8004-1855F82C1B5B}",
            "{40CBC11A-36B2-40BB-9A2D-EAA48973C478}",
            "{8495D468-B2EF-4816-9C2A-67D8D68F0002}",
            "{1E3FC997-DD98-4b47-82E0-D1C5914B0002}",
            "{615FF4AA-898E-466f-8004-1855F82C0002}",
            "{40CBC11A-36B2-40BB-C477-EAA48973C478}",
            "{8495D468-B2EF-4816-C477-67D8D68F0002}",
            "{1E3FC997-DD98-4b47-C477-D1C5914B0002}",
            "{615FF4AA-898E-466f-C477-1855F82C0002}");
        Add("{9BF4DD25-050A-4633-BC8B-0B8B226FC5E8}", 2,
            "{9BF4DD25-050A-4633-BC8B-0B8B226FC5E8}",
            "{5E12C371-F928-40f4-B661-FFC2DC71750E}");
        Add("{D57200E0-8E73-4899-8EEC-0E9AC95C3D40}", 4,
            "{D57200E0-8E73-4899-8EEC-0E9AC95C3D40}",
            "{6E3D2FBA-4A74-426C-88E3-4787E3946543}",
            "{200CC5B5-6F63-4A49-99FF-537DC8EE3DC2}",
            "{488D9D06-46B1-45EA-8DCE-61B1041254A2}");
        Add("{C35B9F7A-7D69-4D1B-9B92-D05CBF4C20D7}", 4,
            "{C35B9F7A-7D69-4D1B-9B92-D05CBF4C20D7}",
            "{A9E3F58D-5DB9-4CEF-8BC1-26DDBDD356C1}",
            "{5BD744B4-195B-4609-91A0-42B69A747349}",
            "{409ECEB5-C9A9-4516-B96C-C87FB2B93F32}",
            "{C35B9F7A-7D69-4D1B-9B92-D05CBF4C20D7}-a",
            "{A9E3F58D-5DB9-4CEF-8BC1-26DDBDD356C1}-a",
            "{5BD744B4-195B-4609-91A0-42B69A747349}-a",
            "{409ECEB5-C9A9-4516-B96C-C87FB2B93F32}-a",
            "{C35B9F7A-7D69-4D1B-9B92-D05CBF4C20D7}-b",
            "{A9E3F58D-5DB9-4CEF-8BC1-26DDBDD356C1}-b",
            "{5BD744B4-195B-4609-91A0-42B69A747349}-b",
            "{409ECEB5-C9A9-4516-B96C-C87FB2B93F32}-b");

        // Miha apartments and condominiums
        Add("{C7536844-7CD0-49e0-8982-2819F5792B32}", 2,
            "{C7536844-7CD0-49e0-8982-2819F5792B32}",
            "{9716E5F8-E2CB-40f9-A9C8-5B599895F32D}");
        Add("{74915C78-348C-4696-8C19-75B9098FB79C}", 2,
            "{74915C78-348C-4696-8C19-75B9098FB79C}",
            "{9E4F3766-CC02-4854-89E9-9DAE9020CDBF}");
        Add("{985CAC71-11BD-44b7-917E-D6D455CE0143}", 2,
            "{985CAC71-11BD-44b7-917E-D6D455CE0143}",
            "{4B6D764D-9DB3-490b-B969-CD2CC1B41893}");
        Add("{712E0D9A-1A79-4fd5-A1A5-B08B3336F047}", 2,
            "{712E0D9A-1A79-4fd5-A1A5-B08B3336F047}",
            "{C1BFC436-71D9-48ab-B43B-9F56D2D0777E}");

        // Osaka Castle
        Add("{12CA8CE9-7D92-44CA-BB96-47C4A60A8316}", 2,
            "{12CA8CE9-7D92-44CA-BB96-47C4A60A8316}",
            "{6432EFFB-3B00-4E00-B4AD-F3DBBB3DD2B6}");

        // BluePhoenix.B690FE5A.TennisCourt
        AddConverted("{TennisCourt-commercial-C000-000a-B690FE5A-狼月}-gs", 2,
            "{TennisCourt-commercial-C000-000a-B690FE5A-狼月}",
            "{TennisCourt-commercial-C000-000b-B690FE5A-狼月}");
        AddConverted("{TennisCourt-commercial-C000-000c-B690FE5A-狼月}-gs", 2,
            "{TennisCourt-commercial-C000-000c-B690FE5A-狼月}",
            "{TennisCourt-commercial-C000-000d-B690FE5A-狼月}");
        AddConverted("{TennisCourt-commercial-C000-000e-B690FE5A-狼月}-gs", 2,
            "{TennisCourt-commercial-C000-000e-B690FE5A-狼月}",
            "{TennisCourt-commercial-C000-000f-B690FE5A-狼月}");

        // FreeTrain.org.name.fujiTV
        AddConverted("{AACA403C-56ED-418C-8444-ED4CB868234C}-gs", 1, "{AACA403C-56ED-418C-8444-ED4CB868234C}");

        // FreeTrain.structure.piugin.1.shino
        AddConverted("{S5776500-E8E5-4D5E-B30A-A0036A6ECDEB}-gs", 1, "{S5776500-E8E5-4D5E-B30A-A0036A6ECDEB}");

        // FreeTrain.structure.piugin.2.shino
        AddConverted("{AE49208E-BEB2-4319-8477-F20E0BF1F1BB}-gs", 1, "{AE49208E-BEB2-4319-8477-F20E0BF1F1BB}");

        // FreeTrain.structure.piugin.3.shino
        AddConverted("{0CB3458F-F256-443E-90E0-ABD10EE737DE}-gs", 1, "{0CB3458F-F256-443E-90E0-ABD10EE737DE}");
        AddConverted("{351E5A00-B2E8-4920-BA2B-F943A0597B90}-gs", 1, "{351E5A00-B2E8-4920-BA2B-F943A0597B90}");
        AddConverted("{7580EF7F-56A4-41F5-B966-8ABF20B36771}-gs", 1, "{7580EF7F-56A4-41F5-B966-8ABF20B36771}");
        AddConverted("{4FA243FA-EB96-4F2B-949D-B353CFBF922E}-gs", 1, "{4FA243FA-EB96-4F2B-949D-B353CFBF922E}");

        // FreeTrain.structure.piugin.4.shino
        AddConverted("{6C9498F6-839C-464F-B824-26DFA4154ED7}-gs", 1, "{6C9498F6-839C-464F-B824-26DFA4154ED7}");

        // FreeTrain.structure.piugin.5.shino
        AddConverted("{0290147F-5B99-463B-978A-E4900510D64E}-gs", 4,
            "{0290147F-5B99-463B-978A-E4900510D64E}",
            "{131FA597-1242-44A8-9AFE-5BF09AC94C6B}",
            "{3AE6CDFF-187C-4603-A8AA-6B1D720803F3}",
            "{C44CF4C8-F4EE-4375-B04A-10C06BDD3E44}");

        // FreeTrain.structure.piugin.6.shino
        AddConverted("{839D3127-4BB0-4E62-A014-5286DC362A21}-gs", 2,
            "{839D3127-4BB0-4E62-A014-5286DC362A21}",
            "{C77698B4-A388-4461-A61F-D4B113B5E470}");
        AddConverted("{683D1CB6-5726-4B5D-9087-3858B7DEC20C}-gs", 4,
            "{683D1CB6-5726-4B5D-9087-3858B7DEC20C}",
            "{32255C46-93EE-46A7-A539-DDEDF486205A}",
            "{62AB9A74-9C2B-4D68-A9EE-2D2BB707CF74}",
            "{3BAAFAD2-F764-4804-A52E-F5C1CE82C79F}");
        AddConverted("{2DECFAE6-7B81-4B07-9C1C-1E419DF7FAB8}-gs", 2,
            "{2DECFAE6-7B81-4B07-9C1C-1E419DF7FAB8}",
            "{95D1C7A1-0818-44BB-9469-3167E9E1213B}");
        AddConverted("{E102FC0C-6DDD-430C-A3E1-1AF80C83FACA}-gs", 4,
            "{E102FC0C-6DDD-430C-A3E1-1AF80C83FACA}",
            "{4147F53A-98ED-44EF-ADF8-C405372AEE1A}",
            "{BB16D01A-8231-4B02-AEAE-1F17CF43CF89}",
            "{4F944FE5-7024-4E0D-B7FC-A14062CA3D77}");

        // FreeTrain.structure.piugin.7.shino
        AddConverted("{21ECC7D2-E865-493D-9FBD-3E945EB219D9}-gs", 4,
            "{21ECC7D2-E865-493D-9FBD-3E945EB219D9}",
            "{C7CF36F1-0E8E-4846-BDE3-147779C776B4}",
            "{8D8A3E10-5A2A-4948-83AB-EC566D0416DD}",
            "{74F83902-D791-4468-8AEC-0E4A66B613A0}");
        AddConverted("{F6519424-C47C-4281-B06E-12D21CDAF121}-gs", 4,
            "{F6519424-C47C-4281-B06E-12D21CDAF121}",
            "{2E2DA89B-9847-468A-B457-8302D7728194}",
            "{235025D1-9B10-4BDE-AFD9-AB998451D42B}",
            "{6C559D81-7CCF-4D6E-8DC7-F9F49E2F0674}");
        AddConverted("{D4ED7A69-2849-49BC-8A72-05B334E2D7B3}-gs", 4,
            "{D4ED7A69-2849-49BC-8A72-05B334E2D7B3}",
            "{035F693E-70F6-4CD5-B60E-29623097612D}",
            "{138ED158-FCC1-4FC0-8060-C768FF6F32FB}",
            "{98E66816-638B-4699-A88B-EF2818D56D17}");

        // FreeTrain.structure.piugin.8.shino
        AddConverted("{E28FF253-365D-49A8-9905-86701E25A1C8}-gs", 4,
            "{46E71BFC-ECCA-4EB7-8D83-EE20B291319B}",
            "{D0D3AF45-5948-4258-939F-BBA961F597C8}",
            "{2818E81A-BA8E-45C7-A529-F1175C8B013F}",
            "{E28FF253-365D-49A8-9905-86701E25A1C8}");
        AddConverted("{9350804F-6BF4-41B1-8DBE-2DF5F209D433}-gs", 4,
            "{9350804F-6BF4-41B1-8DBE-2DF5F209D433}",
            "{943DFED0-5663-47D6-B99A-F40E1CD7A5C9}",
            "{C2836523-5DF8-4D8D-AB8D-C895818A6E20}",
            "{93E7AE34-3553-4A09-9C6C-5580C4E83F7D}");
        AddConverted("{8922C35A-6A7C-4335-9A41-1B163E5C963F}-gs", 4,
            "{8922C35A-6A7C-4335-9A41-1B163E5C963F}",
            "{ECF9404F-F488-4583-9525-8F14751CA087}",
            "{CFD9B856-2602-4F02-B397-73FD6A6EBA0B}",
            "{D5951A77-7281-4D6E-8F51-18B99726CC0B}");
        AddConverted("{00E96F34-4797-4D15-AE23-21DA995105F7}-gs", 4,
            "{00E96F34-4797-4D15-AE23-21DA995105F7}",
            "{3F1B550E-9A53-487E-BEAF-72A19CDC1AA0}",
            "{ED1A8223-9C48-4D4C-AD15-F9AC558CB26A}",
            "{7F170CC2-9BED-4F65-AF20-B5E323819DA8}");

        // Train's plugin Office0002
        AddConverted("{D50BA778-25F4-465B-8A73-4\\6C15F-building0002}-gs", 1, "{D50BA778-25F4-465B-8A73-4\\6C15F-building0002}");

        // com.wakwak.bast.freetrain.underpath
        AddConverted("{nekoneko-nyanyanya-underpath-1}-gs", 4,
            "{nekoneko-nyanyanya-underpath-1}",
            "{nekoneko-nyanyanya-underpath-2}",
            "{nekoneko-nyanyanya-underpath-3}",
            "{nekoneko-nyanyanya-underpath-4}");
        AddConverted("{nekoneko-nyanyanya-underpath-5}-gs", 4,
            "{nekoneko-nyanyanya-underpath-5}",
            "{nekoneko-nyanyanya-underpath-6}",
            "{nekoneko-nyanyanya-underpath-7}",
            "{nekoneko-nyanyanya-underpath-8}");

        // jp.big.ayase.freetrain.road_slope
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-SlopeN}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-SlopeN}",
            "{FreeTrain-AYASE-Hiro-RoadImg-SlopeS}",
            "{FreeTrain-AYASE-Hiro-RoadImg-SlopeW}",
            "{FreeTrain-AYASE-Hiro-RoadImg-SlopeE}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-Slope2N}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-Slope2N}",
            "{FreeTrain-AYASE-Hiro-RoadImg-Slope2S}",
            "{FreeTrain-AYASE-Hiro-RoadImg-Slope2W}",
            "{FreeTrain-AYASE-Hiro-RoadImg-Slope2E}");

        // jp.big.ayase.freetrain.road_station
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a1}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a1}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a3}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a5}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a7}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a2}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a2}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a4}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a6}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01a8}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b1}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b1}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b3}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b5}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b7}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b2}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b2}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b4}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b6}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01b8}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c1}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c1}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c3}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c5}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c7}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c2}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c2}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c4}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c6}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01c8}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d1}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d1}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d3}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d5}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d7}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d2}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d2}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d4}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d6}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl01d8}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a1}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a1}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a3}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a5}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a7}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a2}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a2}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a4}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a6}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02a8}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b1}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b1}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b3}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b5}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b7}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b2}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b2}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b4}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b6}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02b8}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c1}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c1}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c3}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c5}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c7}");
        AddConverted("{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c2}-gs", 4,
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c2}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c4}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c6}",
            "{FreeTrain-AYASE-Hiro-RoadImg-StationImpl02c8}");

        // jp.big.ayase.freetrain.structure.ganpeki
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-01}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-01}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-02}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-02}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-03}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-03}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-04}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-04}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-05}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-05}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-06}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-06}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-07}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-07}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-08}-gs", 1, "{FreeTrain-AYASE-Hiro-StructureImpl-ganpeki-08}");

        // jp.big.ayase.freetrain.structure.plants
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-Plants-01a}-gs", 2,
            "{FreeTrain-AYASE-Hiro-StructureImpl-Plants-01a}",
            "{FreeTrain-AYASE-Hiro-StructureImpl-Plants-01b}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-Plants-02a}-gs", 2,
            "{FreeTrain-AYASE-Hiro-StructureImpl-Plants-02a}",
            "{FreeTrain-AYASE-Hiro-StructureImpl-Plants-02b}");

        // jp.big.ayase.freetrain.structure.roadbridge
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-hashi-01a}-gs", 2,
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-01a}",
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-01b}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-hashi-02a}-gs", 2,
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-02a}",
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-02b}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-hashi-03a}-gs", 2,
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-03a}",
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-03b}");
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-hashi-04a}-gs", 2,
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-04a}",
            "{FreeTrain-AYASE-Hiro-StructureImpl-hashi-04b}");

        // jp.big.ayase.freetrain.structure_patlabor
        AddConverted("{FreeTrain-AYASE-Hiro-StructureImpl-Patlabor01a}-gs", 2,
            "{FreeTrain-AYASE-Hiro-StructureImpl-Patlabor01a}",
            "{FreeTrain-AYASE-Hiro-StructureImpl-Patlabor01b}");

        // jp.co.infoseek.hp.efa-typoon.built
        AddConverted("{TYPHOON-SUPERL-YOKADO-7567171D3CEF}-gs", 1, "{TYPHOON-SUPERL-YOKADO-7567171D3CEF}");
        AddConverted("{TYPHOON-Military-Rader1-7567171D3CEF}-gs", 1, "{TYPHOON-Military-Rader1-7567171D3CEF}");
        AddConverted("{TYPHOON-Military-Rader2-7567171D3CEF}-gs", 1, "{TYPHOON-Military-Rader2-7567171D3CEF}");
        AddConverted("{TYPHOON-Military-Rader3-7567171D3CEF}-gs", 1, "{TYPHOON-Military-Rader3-7567171D3CEF}");
        AddConverted("{TYPHOON-Military-F-15DJ2-7567171D3CEF}-gs", 1, "{TYPHOON-Military-F-15DJ2-7567171D3CEF}");
        // jp.co.infoseek.hp.efa-typoon.builtb: the same radars and fighter, as GenericStructures
        AddConverted("{TYPHOON-Military-Rader1-7567171D3CEF}-gs", 1, "{TYPHOON-Military-Rader1B-7567171D3CEF}-0:0");
        AddConverted("{TYPHOON-Military-Rader2-7567171D3CEF}-gs", 1, "{TYPHOON-Military-Rader2B-7567171D3CEF}-0:0");
        AddConverted("{TYPHOON-Military-Rader3-7567171D3CEF}-gs", 1, "{TYPHOON-Military-Rader3C-7567171D3CEF}-0:0");
        AddConverted("{TYPHOON-Military-F-15DJ2-7567171D3CEF}-gs", 1, "{TYPHOON-Military-F-15DJ2B-7567171D3CEF}-0:0");

        // jp.co.medias.namote.structure
        AddConverted("{A5BD857C-F2A1-4218-936C-C61EA4D28084-1}-gs", 2,
            "{A5BD857C-F2A1-4218-936C-C61EA4D28084-1}",
            "{A5BD857C-F2A1-4218-936C-C61EA4D28084-2}");
        AddConverted("{A5BD857C-F2A1-4218-936C-C61EA4D28085-1}-gs", 2,
            "{A5BD857C-F2A1-4218-936C-C61EA4D28085-1}",
            "{A5BD857C-F2A1-4218-936C-C61EA4D28085-2}");
        AddConverted("{FD978351-73CE-442E-8816-76DBA52E8875-1}-gs", 2,
            "{FD978351-73CE-442E-8816-76DBA52E8875-1}",
            "{FD978351-73CE-442E-8816-76DBA52E8875-2}");
        AddConverted("{FD978351-73CE-442E-8816-76DBA52E8875-3}-gs", 2,
            "{FD978351-73CE-442E-8816-76DBA52E8875-3}",
            "{FD978351-73CE-442E-8816-76DBA52E8875-4}");
        AddConverted("{FD978351-73CE-442E-8816-76DBA52E8875-5}-gs", 2,
            "{FD978351-73CE-442E-8816-76DBA52E8875-5}",
            "{FD978351-73CE-442E-8816-76DBA52E8875-6}");
        AddConverted("{FD978351-73CE-442E-8816-76DBA52E8877-1}-gs", 2,
            "{FD978351-73CE-442E-8816-76DBA52E8877-1}",
            "{FD978351-73CE-442E-8816-76DBA52E8877-2}");
        AddConverted("{FD978351-73CE-442E-8816-76DBA52E8877-3}-gs", 2,
            "{FD978351-73CE-442E-8816-76DBA52E8877-3}",
            "{FD978351-73CE-442E-8816-76DBA52E8877-4}");
        AddConverted("{FD978351-73CE-442E-8816-76DBA52E8877-5}-gs", 2,
            "{FD978351-73CE-442E-8816-76DBA52E8877-5}",
            "{FD978351-73CE-442E-8816-76DBA52E8877-6}");

        // jp.co.tripod.hken.structure
        AddConverted("{3AAB6C26-8C58-4C8C-GSS1-94478B392AE7}-Ags", 2,
            "{3AAB6C26-8C58-4C8C-GSS1-94478B392AE7}-A",
            "{3AAB6C26-8C58-4C8C-GSS1-94478B392AE7}-B");
        AddConverted("{AE1549EB-F7F9-433F-GSS2-1E2A913013FF}-Ags", 2,
            "{AE1549EB-F7F9-433F-GSS2-1E2A913013FF}-A",
            "{3AAB6C26-8C58-4C8C-GSS2-94478B392AE7}-B");
        AddConverted("{52B9BF4A-7AB7-4828-GSS3-249A1A149A24}-Ags", 2,
            "{52B9BF4A-7AB7-4828-GSS3-249A1A149A24}-A",
            "{52B9BF4A-7AB7-4828-GSS3-249A1A149A24}-B");
        AddConverted("{3AAB6C26-8C58-4C8C-GSS4-94478B392AE7}-Ags", 2,
            "{3AAB6C26-8C58-4C8C-GSS4-94478B392AE7}-A",
            "{3AAB6C26-8C58-4C8C-GSS4-94478B392AE7}-B");
        AddConverted("{52B9BF4A-7AB7-4828-GSS5-249A1A149A24}-Ags", 2,
            "{52B9BF4A-7AB7-4828-GSS5-249A1A149A24}-A",
            "{52B9BF4A-7AB7-4828-GSS5-249A1A149A24}-B");
        AddConverted("{7EDDCD3E-C592-4692-CDR1-9603E8E6CF18}-Ags", 2,
            "{7EDDCD3E-C592-4692-CDR1-9603E8E6CF18}-A",
            "{7EDDCD3E-C592-4692-CDR1-9603E8E6CF18}-B",
            "{7EDDCD3E-C592-4692-CDR2-9603E8E6CF18}-A",
            "{7EDDCD3E-C592-4692-CDR2-9603E8E6CF18}-B",
            "{7EDDCD3E-C592-4692-CDR3-9603E8E6CF18}-A",
            "{7EDDCD3E-C592-4692-CDR3-9603E8E6CF18}-B",
            "{7EDDCD3E-C592-4692-CDR4-9603E8E6CF18}-A",
            "{7EDDCD3E-C592-4692-CDR4-9603E8E6CF18}-B");
        AddConverted("{C193B660-3BFC-4F7C-BF2F-449BCED5AE9E}-Ags", 2,
            "{C193B660-3BFC-4F7C-BF2F-449BCED5AE9E}-A",
            "{C193B660-3BFC-4F7C-BF2F-449BCED5AE9E}-B");
        AddConverted("{3AAB6C26-8C58-4C8C-YUB2-94478B392AE7}-Ags", 2,
            "{3AAB6C26-8C58-4C8C-YUB2-94478B392AE7}-A",
            "{3AAB6C26-8C58-4C8C-YUB2-94478B392AE7}-B");
        AddConverted("{568195AB-CEB3-42E9-CON2-5422C86D4DE9}-Ags", 2,
            "{568195AB-CEB3-42E9-CON2-5422C86D4DE9}-A",
            "{568195AB-CEB3-42E9-CON2-5422C86D4DE9}-B");
        AddConverted("{EA3F5C47-D1EF-41A9-CON1-641E6CFEE22B}-Ags", 2,
            "{EA3F5C47-D1EF-41A9-CON1-641E6CFEE22B}-A",
            "{EA3F5C47-D1EF-41A9-CON1-641E6CFEE22B}-B");
        AddConverted("{578195AB-CEB3-42E9-CON6-5422C86D4DC5}-Ags", 2,
            "{578195AB-CEB3-42E9-CON6-5422C86D4DC5}-A",
            "{578195AB-CEB3-42E9-CON6-5422C86D4DC5}-B");
        AddConverted("{578195AB-CEB3-42E9-CON4-5422C86D4DC5}-Ags", 2,
            "{578195AB-CEB3-42E9-CON4-5422C86D4DC5}-A",
            "{578195AB-CEB3-42E9-CON4-5422C86D4DC5}-B");
        AddConverted("{578195AB-CEB3-42E9-CON5-5422C86D4DC5}-Ags", 2,
            "{578195AB-CEB3-42E9-CON5-5422C86D4DC5}-A",
            "{578195AB-CEB3-42E9-CON5-5422C86D4DC5}-B");
        AddConverted("{568195AB-CEB3-42E9-CON3-5422C86D4DC5}-Ags", 2,
            "{568195AB-CEB3-42E9-CON3-5422C86D4DC5}-A",
            "{568195AB-CEB3-42E9-CON3-5422C86D4DC5}-B");
        AddConverted("{578195AB-CEB3-42E9-CON7-5422C86D4DC5}-Ags", 2,
            "{578195AB-CEB3-42E9-CON7-5422C86D4DC5}-A",
            "{578195AB-CEB3-42E9-CON7-5422C86D4DC5}-B");
        AddConverted("{3AAB6C26-8C58-4C8C-RES1-94478B392AE7}-Ags", 2,
            "{3AAB6C26-8C58-4C8C-RES1-94478B392AE7}-A",
            "{3AAB6C26-8C58-4C8C-RES1-94478B392AE7}-B");
        AddConverted("{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-Ags", 2,
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-A",
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-B");
        AddConverted("{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-Cgs", 2,
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-C",
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-D");
        AddConverted("{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-Egs", 2,
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-E",
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-F");
        AddConverted("{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-Ggs", 2,
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-G",
            "{3AAB6C26-8C58-4C8C-MES1-94478B392AE7}-H");

        // jp.geocities.mogami00.NY1bilding: AdditionalPluginSet joins the two facings, each formerly a
        // GenericStructure of its own, in one selector.
        aliases.Add("{D5810FA5-8DF4-4235-8D5A-C5BEA7828962}-1-0:0", "{D5810FA5-8DF4-4235-8D5A-C5BEA7828962}-0-0:1");

        // jp.geocities.mogami00.NY2bilding
        AddConverted("{39A2426B-3B43-4B0F-9BFD-F6850EE9476A}-gs", 1, "{39A2426B-3B43-4B0F-9BFD-F6850EE9476A}");

        // jp.geocities.mogami00.high_apart1
        AddConverted("{062B8F4A-F404-4B74-B40E-D8F44124A050}-gs", 1, "{062B8F4A-F404-4B74-B40E-D8F44124A050}");

        // jp.geocities.mogami00.house001
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-0");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-0gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-1");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-1gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-2");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-2gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-3");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-3gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-4");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-4gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-5");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-5gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-6");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-6gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-7");
        AddConverted("{23BCFE49-F037-47DF-8D24-9D89749762B7}-7gs", 1, "{23BCFE49-F037-47DF-8D24-9D89749762B7}-8");

        // jp.geocities.mogami00.kamikaze
        AddConverted("{8753CB0B-6B55-4508-8A01-14763E0C38D5}-gs", 1, "{8753CB0B-6B55-4508-8A01-14763E0C38D5}");

        // jp.geocities.mogami00.tank
        AddConverted("{FE61055B-ACE7-4E6D-B10F-C73DDA698A2B}-gs", 1, "{FE61055B-ACE7-4E6D-B10F-C73DDA698A2B}");

        // jp.geocities.mogami00.tawer36
        AddConverted("{37DF0EE7-6EA7-4D07-BE5A-FDD33FC9E91A}-gs", 1, "{37DF0EE7-6EA7-4D07-BE5A-FDD33FC9E91A}");

        // jp.zaq.pant012.structure.baseballstadium
        AddConverted("{hanshin-yuusyou-mezasite-gangare}-gs", 1, "{hanshin-yuusyou-mezasite-gangare}");
        AddConverted("{nekoneko-nyanyanya-ground-overridtest}-gs", 1, "{nekoneko-nyanyanya-ground-overridtest}");

        // jp.zaq.pant012.structure.ctowers
        AddConverted("{F5776500-E8E5-4D5E-B30A-A0036A6ECDEB}-gs", 1, "{F5776500-E8E5-4D5E-B30A-A0036A6ECDEB}");

        // noriwaku
        AddConverted("{rk-0003-A0036A6ECDEB}-gs", 2,
            "{rk-0003-A0036A6ECDEB}",
            "{rk-0004-A0036A6ECDEB}");
        AddConverted("{rk-0001-A0036A6ECDEB}-gs", 1, "{rk-0001-A0036A6ECDEB}");
        AddConverted("{rk-0002-A0036A6ECDEB}-gs", 3,
            "{rk-0002-A0036A6ECDEB}",
            "{rk-0010-A0036A6ECDEB}",
            "{rk-0012-A0036A6ECDEB}");
        AddConverted("{rk-0005-A0036A6ECDEB}-gs", 1, "{rk-0005-A0036A6ECDEB}");
        AddConverted("{rk-0006-A0036A6ECDEB}-gs", 3,
            "{rk-0006-A0036A6ECDEB}",
            "{rk-0007-A0036A6ECDEB}",
            "{rk-0008-A0036A6ECDEB}");
        AddConverted("{rk-0009-A0036A6ECDEB}-gs", 2,
            "{rk-0009-A0036A6ECDEB}",
            "{rk-0011-A0036A6ECDEB}");

        // org.daihukyou.freetrain.structure.shibayama
        AddConverted("{1EBA4A26-C35D-4209-9C71-AA9B1237C14C}-gs", 2,
            "{1EBA4A26-C35D-4209-9C71-AA9B1237C14C}",
            "{1EBA4A26-C35D-4209-9C71-AA9B1237C14A}");

        // org.kohsuke.freetrain.structure.tebou
        AddConverted("{S5776500-11118-hana-C300-A0036A6ECDEB}-gs", 2,
            "{S5776500-11118-hana-C300-A0036A6ECDEB}",
            "{S5776500-11118-hana-C301-A0036A6ECDEB}");
        AddConverted("{S5776500-11118-hana-C302-A0036A6ECDEB}-gs", 2,
            "{S5776500-11118-hana-C302-A0036A6ECDEB}",
            "{S5776500-11118-hana-C303-A0036A6ECDEB}");
        AddConverted("{S5776500-11118-hana-C304-A0036A6ECDEB}-gs", 2,
            "{S5776500-11118-hana-C304-A0036A6ECDEB}",
            "{S5776500-11118-hana-C305-A0036A6ECDEB}");
        AddConverted("{S5776500-11118-hana-C306-A0036A6ECDEB}-gs", 2,
            "{S5776500-11118-hana-C306-A0036A6ECDEB}",
            "{S5776500-11118-hana-C307-A0036A6ECDEB}");
        AddConverted("{S5776500-11118-hana-C308-A0036A6ECDEB}-gs", 2,
            "{S5776500-11118-hana-C308-A0036A6ECDEB}",
            "{S5776500-11118-hana-C309-A0036A6ECDEB}");
        AddConverted("{S5776500-11118-hana-C310-A0036A6ECDEB}-gs", 2,
            "{S5776500-11118-hana-C310-A0036A6ECDEB}",
            "{S5776500-11118-hana-C311-A0036A6ECDEB}");
        AddConverted("{S5776500-11118-hana-C312-A0036A6ECDEB}-gs", 2,
            "{S5776500-11118-hana-C312-A0036A6ECDEB}",
            "{S5776500-11118-hana-C313-A0036A6ECDEB}");

        // org.kohsuke.freetrain.structure.teha
        AddConverted("{B7330314-2AB8-48CB-842A-083088D1E239}-gs", 2,
            "{B7330314-2AB8-48CB-842A-083088D1E239}",
            "{275F3C07-94DC-4D79-B356-D53A4BBD514B}");
        AddConverted("{E1346B3F-4B69-4831-9433-5B82F3C83324}-gs", 1, "{E1346B3F-4B69-4831-9433-5B82F3C83324}");
        AddConverted("{B14C68C1-22CC-4BD1-B5B9-0429106E1B01}-gs", 2,
            "{B14C68C1-22CC-4BD1-B5B9-0429106E1B01}",
            "{825023F3-C5FA-4E68-9EFC-DB03005A0424}");
        AddConverted("{13C1C973-27E8-40B3-AE37-139F39D68B89}-gs", 1, "{13C1C973-27E8-40B3-AE37-139F39D68B89}");
        AddConverted("{DFE65244-99FE-48B4-A8A7-C3AE17178798}-gs", 1, "{DFE65244-99FE-48B4-A8A7-C3AE17178798}");
        AddConverted("{2679B42F-D747-488A-B327-6CF0CD2577DC}-gs", 1, "{2679B42F-D747-488A-B327-6CF0CD2577DC}");
        AddConverted("{E24C700F-40D3-4397-B4B3-6C9C98ECA774}-gs", 1, "{E24C700F-40D3-4397-B4B3-6C9C98ECA774}");
        AddConverted("{619F301B-EB53-4FA9-8B69-6A80E9C3DD42}-gs", 1, "{619F301B-EB53-4FA9-8B69-6A80E9C3DD42}");
        AddConverted("{5FF50C0C-BECF-4AFD-AA82-EEBE3D609BA8}-gs", 1, "{5FF50C0C-BECF-4AFD-AA82-EEBE3D609BA8}");
        AddConverted("{F5B4222A-3EA0-4F98-BECD-1F32B5E64932}-gs", 1, "{F5B4222A-3EA0-4F98-BECD-1F32B5E64932}");
        AddConverted("{2EAF3250-AA84-4B86-9F79-02D2A3DD931E}-gs", 1, "{2EAF3250-AA84-4B86-9F79-02D2A3DD931E}");
        AddConverted("{1A87615B-4B76-443F-8417-728D6BF0361A}-gs", 1, "{1A87615B-4B76-443F-8417-728D6BF0361A}");
        AddConverted("{7D039D58-B250-4A93-AE83-DD81BA77B757}-gs", 1, "{7D039D58-B250-4A93-AE83-DD81BA77B757}");
        AddConverted("{CC6A8B66-BE28-4863-B5E5-18F238938B00}-gs", 1, "{CC6A8B66-BE28-4863-B5E5-18F238938B00}");
        AddConverted("{7225141D-052F-4642-A084-8583DFE3484F}-gs", 1, "{7225141D-052F-4642-A084-8583DFE3484F}");
        AddConverted("{FBDDC8DC-8E9D-422B-AD97-B7E9157D3D62}-gs", 1, "{FBDDC8DC-8E9D-422B-AD97-B7E9157D3D62}");
        AddConverted("{6323EA1B-3D1E-4E7D-BEB9-1D6E6ED2E1A1}-gs", 1, "{6323EA1B-3D1E-4E7D-BEB9-1D6E6ED2E1A1}");
        AddConverted("{A9823026-15C6-4836-905D-9DFE38E119A1}-gs", 1, "{A9823026-15C6-4836-905D-9DFE38E119A1}");
        AddConverted("{F752307B-C840-4162-9307-316389B29CF8}-gs", 1, "{F752307B-C840-4162-9307-316389B29CF8}");
        AddConverted("{189F360B-CC55-4ACA-B406-1DD689F9D2E6}-gs", 1, "{189F360B-CC55-4ACA-B406-1DD689F9D2E6}");
        AddConverted("{947753DE-3568-440D-9D66-02D405001C32}-0gs", 4,
            "{947753DE-3568-440D-9D66-02D405001C32}-0",
            "{947753DE-3568-440D-9D66-02D405001C32}-1",
            "{947753DE-3568-440D-9D66-02D405001C32}-2",
            "{947753DE-3568-440D-9D66-02D405001C32}-3");
        AddConverted("{947753DE-3568-440D-9D66-02D405001C32}-4gs", 1, "{947753DE-3568-440D-9D66-02D405001C32}-4");
        AddConverted("{53134BEE-9DE4-4660-9966-01764EC731D0}-gs", 1, "{53134BEE-9DE4-4660-9966-01764EC731D0}");
        AddConverted("{61CD8A5D-6A2D-4EC6-A1AA-99319C83EC2E}-gs", 1, "{61CD8A5D-6A2D-4EC6-A1AA-99319C83EC2E}");
        AddConverted("{C4A9FCAA-2754-409B-ABE3-573EF5DE92E6}-gs", 1, "{C4A9FCAA-2754-409B-ABE3-573EF5DE92E6}");
        AddConverted("{DFBD51DE-E6D1-4CE0-BD2F-5C0E1CBC61FE}-gs", 1, "{DFBD51DE-E6D1-4CE0-BD2F-5C0E1CBC61FE}");
        AddConverted("{F34E2C0D-9ECE-4590-A25A-3203BA9184C8}-gs", 1, "{F34E2C0D-9ECE-4590-A25A-3203BA9184C8}");
        AddConverted("{5C13B5F3-7CDF-44A4-9C59-3D359E4DB6FE}-gs", 1, "{5C13B5F3-7CDF-44A4-9C59-3D359E4DB6FE}");
        AddConverted("{54A932D2-12BE-44BF-8E63-B517E93354F8}-gs", 1, "{54A932D2-12BE-44BF-8E63-B517E93354F8}");

        // org.kohsuke.freetrain.sturucture.shopping-center
        AddConverted("{88FE76FB-7343-11D7-A4B7-A959391A9B37}-gs", 4,
            "{88FE76FB-7343-11D7-A4B7-A959391A9B37}",
            "{88FE76FC-7343-11D7-A4B7-A959391A9B37}",
            "{88FE76FD-7343-11D7-A4B7-A959391A9B37}",
            "{88FE76FE-7343-11D7-A4B7-A959391A9B37}");
        AddConverted("{88FE76FF-7343-11D7-A4B7-A959391A9B37}-gs", 2,
            "{88FE76FF-7343-11D7-A4B7-A959391A9B37}",
            "{88FE7700-7343-11D7-A4B7-A959391A9B37}");
        AddConverted("{88FE7702-7343-11D7-A4B7-A959391A9B37}-gs", 2,
            "{88FE7702-7343-11D7-A4B7-A959391A9B37}",
            "{88FE7703-7343-11D7-A4B7-A959391A9B37}");
        AddConverted("{88FE7704-7343-11D7-A4B7-A959391A9B37}-gs", 2,
            "{88FE7704-7343-11D7-A4B7-A959391A9B37}",
            "{88FE7705-7343-11D7-A4B7-A959391A9B37}");
        AddConverted("{88FE7706-7343-11D7-A4B7-A959391A9B37}-gs", 2,
            "{88FE7706-7343-11D7-A4B7-A959391A9B37}",
            "{88FE7707-7343-11D7-A4B7-A959391A9B37}");

        // rk-minato
        AddConverted("{rk-minato-n001}-gs", 2,
            "{rk-miato-n001}-0:0",
            "{rk-miato-n002}-0:0");
        AddConverted("{rk-minato-n003}-gs", 2,
            "{rk-miato-n003}-0:0",
            "{rk-miato-n004}-0:0");
        AddConverted("{rk-minato-n005}-gs", 2,
            "{rk-miato-n005}-0:0",
            "{rk-miato-n006}-0:0");
        AddConverted("{rk-minato-n007}-gs", 2,
            "{rk-miato-n007}-0:0",
            "{rk-miato-n008}-0:0");
        AddConverted("{rk-minato-n010}-gs", 2,
            "{rk-miato-n009}-0:0",
            "{rk-miato-n010}-0:0");
        // The 2010 plugin sets, up to V2 2.1.0.4, declared the same ten as plain commercial buildings.
        AddConverted("{rk-minato-n001}-gs", 2, "{rk-miato-n001}", "{rk-miato-n002}");
        AddConverted("{rk-minato-n003}-gs", 2, "{rk-miato-n003}", "{rk-miato-n004}");
        AddConverted("{rk-minato-n005}-gs", 2, "{rk-miato-n005}", "{rk-miato-n006}");
        AddConverted("{rk-minato-n007}-gs", 2, "{rk-miato-n007}", "{rk-miato-n008}");
        AddConverted("{rk-minato-n010}-gs", 2, "{rk-miato-n009}", "{rk-miato-n010}");

        // yualove.freetrain.structure.2k
        AddConverted("{D50BA778-25F4-465B-8A73-4C15F8772362}-gs", 1, "{D50BA778-25F4-465B-8A73-4C15F8772362}");

        return aliases;
    }
}
