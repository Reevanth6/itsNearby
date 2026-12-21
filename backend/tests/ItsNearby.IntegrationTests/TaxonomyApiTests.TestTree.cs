using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The category tree the detail tests read: a root, a child, a hidden child, a profile and attributes, among them
/// ENUM attributes labelled in English only and in Kannada only (DEC-062). Removed after each test.
/// </summary>
public sealed partial class TaxonomyApiTests
{
    private async Task CreateTestTreeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO taxonomy.categories (id, parent_id, slug, kind, cluster, depth, path, sort_order, is_active)
            VALUES (@root, NULL, 'zz-test-agents', 'SERVICE', 'FINANCE', 0, '/zz-test-agents/', 9000, true),
                   (@child, @root, 'zz-test-agent-branch', 'SERVICE', 'FINANCE', 1,
                    '/zz-test-agents/zz-test-agent-branch/', 1, true),
                   (@hidden, @root, 'zz-test-hidden', 'SERVICE', 'FINANCE', 1, '/zz-test-agents/zz-test-hidden/', 2,
                    false);
            INSERT INTO taxonomy.category_translations (category_id, locale, name, description)
            VALUES (@root, 'en', 'Test agents', NULL), (@child, 'en', 'Test agent branch', 'Test detail'),
                   (@child, 'kn', 'ಪರೀಕ್ಷಾ ಶಾಖೆ', 'ಪರೀಕ್ಷೆ ವಿವರ'), (@hidden, 'en', 'Hidden', NULL);
            INSERT INTO taxonomy.category_profiles (id, category_id, required_credential, allowed_price_types,
                is_directory_only)
            VALUES (@profile, @child, 'RERA', '{}', true);
            INSERT INTO taxonomy.attribute_definitions (id, category_id, key, data_type, enum_values, label_en,
                label_kn, enum_labels_en, enum_labels_kn)
            VALUES (@rootLicence, @root, 'licence_no', 'TEXT', NULL, 'Licence number', 'ಪರವಾನಗಿ ಸಂಖ್ಯೆ', NULL, NULL),
                   (@rootSize, @root, 'branch_count', 'ENUM', '{SMALL,LARGE}', 'Size', NULL, '{Small,Large}', NULL),
                   (@childLicence, @child, 'licence_no', 'TEXT', NULL, 'Branch licence number',
                    'ಪರವಾನಗಿ ಸಂಖ್ಯೆ (ಶಾಖೆ)', NULL, NULL),
                   (@childSeat, @child, 'seat_type', 'ENUM', '{AISLE,WINDOW}', 'Seat', NULL, NULL,
                    '{ಬದಿ,ಕಿಟಕಿ}');
            """, new
        {
            root = TestRootId,
            child = TestChildId,
            hidden = TestHiddenId,
            profile = Guid.Parse("0193f000-0000-7000-8000-000000000011"),
            rootLicence = Guid.Parse("0193f000-0000-7000-8000-000000000021"),
            rootSize = Guid.Parse("0193f000-0000-7000-8000-000000000022"),
            childLicence = Guid.Parse("0193f000-0000-7000-8000-000000000023"),
            childSeat = Guid.Parse("0193f000-0000-7000-8000-000000000024")
        });
    }

    private async Task DeleteTestTreeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            DELETE FROM taxonomy.attribute_definitions WHERE category_id = ANY (@ids);
            DELETE FROM taxonomy.category_profiles WHERE category_id = ANY (@ids);
            DELETE FROM taxonomy.category_translations WHERE category_id = ANY (@ids);
            DELETE FROM taxonomy.categories WHERE parent_id = ANY (@ids);
            DELETE FROM taxonomy.categories WHERE id = ANY (@ids);
            """, new { ids = new[] { TestRootId, TestChildId, TestHiddenId } });
    }
}
