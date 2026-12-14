\connect quickappdb

INSERT INTO "AppCustomers" ("Id", "Name", "Email", "PhoneNumber", "Address", "City", "Gender", "CreatedBy", "UpdatedBy", "CreatedDate", "UpdatedDate")
VALUES
    (1001, 'Seeded Alice', 'alice.seeded@quickapp.test', '+1-555-0101', '100 Test Way', 'Colombo', 1, 'seed', 'seed', NOW() AT TIME ZONE 'utc', NOW() AT TIME ZONE 'utc'),
    (1002, 'Seeded Bob', 'bob.seeded@quickapp.test', '+1-555-0102', '200 Test Way', 'Kandy', 2, 'seed', 'seed', NOW() AT TIME ZONE 'utc', NOW() AT TIME ZONE 'utc')
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO "AppProductCategories" ("Id", "Name", "Description", "CreatedBy", "UpdatedBy", "CreatedDate", "UpdatedDate")
VALUES
    (1001, 'Test Vehicles', 'Seeded test category', 'seed', 'seed', NOW() AT TIME ZONE 'utc', NOW() AT TIME ZONE 'utc')
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO "AppProducts" ("Id", "Name", "Description", "BuyingPrice", "SellingPrice", "UnitsInStock", "IsActive", "IsDiscontinued", "ProductCategoryId", "CreatedBy", "UpdatedBy", "CreatedDate", "UpdatedDate")
VALUES
    (1001, 'Test Laptop Pro', 'Seeded test laptop', 900.00, 1299.99, 25, TRUE, FALSE, 1001, 'seed', 'seed', NOW() AT TIME ZONE 'utc', NOW() AT TIME ZONE 'utc'),
    (1002, 'Test Mechanical Keyboard', 'Seeded test keyboard', 80.00, 149.50, 50, TRUE, FALSE, 1001, 'seed', 'seed', NOW() AT TIME ZONE 'utc', NOW() AT TIME ZONE 'utc')
ON CONFLICT ("Id") DO NOTHING;

SELECT setval(pg_get_serial_sequence('"AppCustomers"', 'Id'), GREATEST((SELECT COALESCE(MAX("Id"), 1) FROM "AppCustomers"), 1002));
SELECT setval(pg_get_serial_sequence('"AppProductCategories"', 'Id'), GREATEST((SELECT COALESCE(MAX("Id"), 1) FROM "AppProductCategories"), 1001));
SELECT setval(pg_get_serial_sequence('"AppProducts"', 'Id'), GREATEST((SELECT COALESCE(MAX("Id"), 1) FROM "AppProducts"), 1002));

\connect orderdb

INSERT INTO orders (id, customer_id, status, discount, total_amount, comments, created_at, updated_at)
VALUES
    (1001, 1001, 'Confirmed', 10.00, 1289.99, 'Seeded initial order', NOW() AT TIME ZONE 'utc', NULL),
    (1002, 1002, 'Pending', 0.00, 299.00, 'Seeded second order', NOW() AT TIME ZONE 'utc', NULL)
ON CONFLICT (id) DO NOTHING;

INSERT INTO order_items (id, order_id, product_id, product_name, unit_price, quantity, discount, line_total)
VALUES
    (1001, 1001, 1001, 'Test Laptop Pro', 1299.99, 1, 0.00, 1299.99),
    (1002, 1002, 1002, 'Test Mechanical Keyboard', 149.50, 2, 0.00, 299.00)
ON CONFLICT (id) DO NOTHING;

SELECT setval(pg_get_serial_sequence('orders', 'id'), GREATEST((SELECT COALESCE(MAX(id), 1) FROM orders), 1002));
SELECT setval(pg_get_serial_sequence('order_items', 'id'), GREATEST((SELECT COALESCE(MAX(id), 1) FROM order_items), 1002));
