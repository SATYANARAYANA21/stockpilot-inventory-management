using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace StockPilot.Api;

[DbContext(typeof(InventoryDb))]
[Migration("20261212000100_InitialInventory")]
public sealed class InitialInventory : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE [Accounts] (
            [Id] uniqueidentifier NOT NULL,
            [Login] nvarchar(64) NOT NULL,
            [Role] nvarchar(12) NOT NULL,
            [PasswordHash] nvarchar(max) NOT NULL,
            CONSTRAINT [PK_Accounts] PRIMARY KEY ([Id]),
            CONSTRAINT [CK_Accounts_Role] CHECK ([Role] IN ('Admin', 'Employee'))
        );
        CREATE UNIQUE INDEX [IX_Accounts_Login] ON [Accounts] ([Login]);

        CREATE TABLE [Items] (
            [Id] uniqueidentifier NOT NULL,
            [Sku] nvarchar(40) NOT NULL,
            [Name] nvarchar(120) NOT NULL,
            [ReorderPoint] int NOT NULL,
            CONSTRAINT [PK_Items] PRIMARY KEY ([Id]),
            CONSTRAINT [CK_Items_ReorderPoint] CHECK ([ReorderPoint] >= 0)
        );
        CREATE UNIQUE INDEX [IX_Items_Sku] ON [Items] ([Sku]);

        CREATE TABLE [Warehouses] (
            [Id] uniqueidentifier NOT NULL,
            [Code] nvarchar(40) NOT NULL,
            [Name] nvarchar(120) NOT NULL,
            CONSTRAINT [PK_Warehouses] PRIMARY KEY ([Id])
        );
        CREATE UNIQUE INDEX [IX_Warehouses_Code] ON [Warehouses] ([Code]);

        CREATE TABLE [Balances] (
            [ItemId] uniqueidentifier NOT NULL,
            [WarehouseId] uniqueidentifier NOT NULL,
            [OnHand] int NOT NULL,
            CONSTRAINT [PK_Balances] PRIMARY KEY ([ItemId], [WarehouseId]),
            CONSTRAINT [FK_Balances_Items_ItemId] FOREIGN KEY ([ItemId]) REFERENCES [Items] ([Id]),
            CONSTRAINT [FK_Balances_Warehouses_WarehouseId] FOREIGN KEY ([WarehouseId]) REFERENCES [Warehouses] ([Id]),
            CONSTRAINT [CK_Balances_OnHand] CHECK ([OnHand] >= 0)
        );
        CREATE INDEX [IX_Balances_WarehouseId] ON [Balances] ([WarehouseId]);

        CREATE TABLE [Movements] (
            [Id] bigint IDENTITY(1,1) NOT NULL,
            [ItemId] uniqueidentifier NOT NULL,
            [WarehouseId] uniqueidentifier NOT NULL,
            [AccountId] uniqueidentifier NOT NULL,
            [Change] int NOT NULL,
            [ResultingBalance] int NOT NULL,
            [RecordedAt] datetimeoffset NOT NULL,
            CONSTRAINT [PK_Movements] PRIMARY KEY ([Id]),
            CONSTRAINT [FK_Movements_Items_ItemId] FOREIGN KEY ([ItemId]) REFERENCES [Items] ([Id]),
            CONSTRAINT [FK_Movements_Warehouses_WarehouseId] FOREIGN KEY ([WarehouseId]) REFERENCES [Warehouses] ([Id]),
            CONSTRAINT [FK_Movements_Accounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [Accounts] ([Id]),
            CONSTRAINT [CK_Movements_Change] CHECK ([Change] <> 0 AND [ResultingBalance] >= 0)
        );
        CREATE INDEX [IX_Movements_ItemId] ON [Movements] ([ItemId]);
        CREATE INDEX [IX_Movements_WarehouseId] ON [Movements] ([WarehouseId]);
        CREATE INDEX [IX_Movements_AccountId] ON [Movements] ([AccountId]);
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP TABLE [Movements];
        DROP TABLE [Balances];
        DROP TABLE [Warehouses];
        DROP TABLE [Items];
        DROP TABLE [Accounts];
        """);
}
