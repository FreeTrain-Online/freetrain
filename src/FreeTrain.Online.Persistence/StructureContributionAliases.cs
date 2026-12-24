using System.Globalization;

namespace FreeTrain.Online.Persistence;

internal static class StructureContributionAliases
{
    private static readonly Dictionary<string, string> children = CreateAliases();

    public static string? GeneratedChild(string id) => children.GetValueOrDefault(id);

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

        return aliases;
    }
}
