CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (
    `MigrationId` varchar(150) NOT NULL,
    `ProductVersion` varchar(32) NOT NULL,
    PRIMARY KEY (`MigrationId`)
);

START TRANSACTION;
IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220010937_InitialCreate')
BEGIN
    CREATE TABLE `Settings` (
        `Key` varchar(100) NOT NULL,
        `Value` varchar(500) NOT NULL,
        `Description` varchar(250) NULL,
        PRIMARY KEY (`Key`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220010937_InitialCreate')
BEGIN
    INSERT INTO `Settings` (`Key`, `Description`, `Value`)
    VALUES ('CompanyName', 'اسم الشركة على الواجهة والتقارير', 'شركة التوصيل');
    SELECT ROW_COUNT();

    INSERT INTO `Settings` (`Key`, `Description`, `Value`)
    VALUES ('CurrencyCode', 'رمز العملة الأساسية', 'USD');
    SELECT ROW_COUNT();

    INSERT INTO `Settings` (`Key`, `Description`, `Value`)
    VALUES ('CurrencySymbol', 'الرمز اللي بيطلع جنب المبالغ', '$');
    SELECT ROW_COUNT();

END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220010937_InitialCreate')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261220010937_InitialCreate', '10.0.16');
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220160722_AddDriversAndFee')
BEGIN
    CREATE TABLE `Drivers` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `Name` varchar(100) NOT NULL,
        `Phone` varchar(30) NOT NULL,
        `Notes` varchar(250) NULL,
        `CommissionPerOrder` decimal(10,2) NULL,
        `IsActive` tinyint(1) NOT NULL,
        `CreatedAt` datetime(6) NOT NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220160722_AddDriversAndFee')
BEGIN
    INSERT INTO `Settings` (`Key`, `Description`, `Value`)
    VALUES ('DefaultDeliveryFee', 'عمولة الدرايفر الافتراضية عن كل طلبية واصلة', '1.5');
    SELECT ROW_COUNT();

END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220160722_AddDriversAndFee')
BEGIN
    CREATE UNIQUE INDEX `IX_Drivers_Phone` ON `Drivers` (`Phone`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220160722_AddDriversAndFee')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261220160722_AddDriversAndFee', '10.0.16');
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    CREATE TABLE `Areas` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `Name` varchar(100) NOT NULL,
        `IsActive` tinyint(1) NOT NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    CREATE TABLE `Orders` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `OrderDate` date NOT NULL,
        `Reference` varchar(50) NULL,
        `CustomerName` varchar(100) NULL,
        `CustomerPhone` varchar(30) NOT NULL,
        `AreaId` int NOT NULL,
        `Address` varchar(250) NULL,
        `Amount` decimal(10,2) NOT NULL,
        `DriverId` int NOT NULL,
        `Status` int NOT NULL,
        `Commission` decimal(10,2) NOT NULL,
        `Notes` varchar(250) NULL,
        `CreatedAt` datetime(6) NOT NULL,
        `DeliveredAt` datetime(6) NULL,
        PRIMARY KEY (`Id`),
        CONSTRAINT `FK_Orders_Areas_AreaId` FOREIGN KEY (`AreaId`) REFERENCES `Areas` (`Id`) ON DELETE RESTRICT,
        CONSTRAINT `FK_Orders_Drivers_DriverId` FOREIGN KEY (`DriverId`) REFERENCES `Drivers` (`Id`) ON DELETE RESTRICT
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    CREATE UNIQUE INDEX `IX_Areas_Name` ON `Areas` (`Name`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    CREATE INDEX `IX_Orders_AreaId` ON `Orders` (`AreaId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    CREATE INDEX `IX_Orders_CustomerPhone` ON `Orders` (`CustomerPhone`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    CREATE INDEX `IX_Orders_DriverId_OrderDate` ON `Orders` (`DriverId`, `OrderDate`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    CREATE INDEX `IX_Orders_OrderDate` ON `Orders` (`OrderDate`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220192533_AddAreasAndOrders')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261220192533_AddAreasAndOrders', '10.0.16');
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `AspNetRoles` (
        `Id` varchar(255) NOT NULL,
        `Name` varchar(256) NULL,
        `NormalizedName` varchar(256) NULL,
        `ConcurrencyStamp` longtext NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `AspNetUsers` (
        `Id` varchar(255) NOT NULL,
        `FullName` varchar(100) NOT NULL,
        `UserName` varchar(256) NULL,
        `NormalizedUserName` varchar(256) NULL,
        `Email` varchar(256) NULL,
        `NormalizedEmail` varchar(256) NULL,
        `EmailConfirmed` tinyint(1) NOT NULL,
        `PasswordHash` longtext NULL,
        `SecurityStamp` longtext NULL,
        `ConcurrencyStamp` longtext NULL,
        `PhoneNumber` longtext NULL,
        `PhoneNumberConfirmed` tinyint(1) NOT NULL,
        `TwoFactorEnabled` tinyint(1) NOT NULL,
        `LockoutEnd` datetime(6) NULL,
        `LockoutEnabled` tinyint(1) NOT NULL,
        `AccessFailedCount` int NOT NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `Settlements` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `DriverId` int NOT NULL,
        `Day` date NOT NULL,
        `DeliveredCount` int NOT NULL,
        `ReturnedCount` int NOT NULL,
        `CollectedAmount` decimal(12,2) NOT NULL,
        `Commission` decimal(12,2) NOT NULL,
        `PreviousBalance` decimal(12,2) NOT NULL,
        `AmountDue` decimal(12,2) NOT NULL,
        `AmountReceived` decimal(12,2) NOT NULL,
        `Balance` decimal(12,2) NOT NULL,
        `Notes` varchar(250) NULL,
        `SettledAt` datetime(6) NOT NULL,
        `SettledBy` varchar(100) NOT NULL,
        PRIMARY KEY (`Id`),
        CONSTRAINT `FK_Settlements_Drivers_DriverId` FOREIGN KEY (`DriverId`) REFERENCES `Drivers` (`Id`) ON DELETE RESTRICT
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `AspNetRoleClaims` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `RoleId` varchar(255) NOT NULL,
        `ClaimType` longtext NULL,
        `ClaimValue` longtext NULL,
        PRIMARY KEY (`Id`),
        CONSTRAINT `FK_AspNetRoleClaims_AspNetRoles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `AspNetRoles` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `AspNetUserClaims` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `UserId` varchar(255) NOT NULL,
        `ClaimType` longtext NULL,
        `ClaimValue` longtext NULL,
        PRIMARY KEY (`Id`),
        CONSTRAINT `FK_AspNetUserClaims_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `AspNetUserLogins` (
        `LoginProvider` varchar(128) NOT NULL,
        `ProviderKey` varchar(128) NOT NULL,
        `ProviderDisplayName` longtext NULL,
        `UserId` varchar(255) NOT NULL,
        PRIMARY KEY (`LoginProvider`, `ProviderKey`),
        CONSTRAINT `FK_AspNetUserLogins_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `AspNetUserRoles` (
        `UserId` varchar(255) NOT NULL,
        `RoleId` varchar(255) NOT NULL,
        PRIMARY KEY (`UserId`, `RoleId`),
        CONSTRAINT `FK_AspNetUserRoles_AspNetRoles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `AspNetRoles` (`Id`) ON DELETE CASCADE,
        CONSTRAINT `FK_AspNetUserRoles_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE TABLE `AspNetUserTokens` (
        `UserId` varchar(255) NOT NULL,
        `LoginProvider` varchar(128) NOT NULL,
        `Name` varchar(128) NOT NULL,
        `Value` longtext NULL,
        PRIMARY KEY (`UserId`, `LoginProvider`, `Name`),
        CONSTRAINT `FK_AspNetUserTokens_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE INDEX `IX_AspNetRoleClaims_RoleId` ON `AspNetRoleClaims` (`RoleId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE UNIQUE INDEX `RoleNameIndex` ON `AspNetRoles` (`NormalizedName`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE INDEX `IX_AspNetUserClaims_UserId` ON `AspNetUserClaims` (`UserId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE INDEX `IX_AspNetUserLogins_UserId` ON `AspNetUserLogins` (`UserId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE INDEX `IX_AspNetUserRoles_RoleId` ON `AspNetUserRoles` (`RoleId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE INDEX `EmailIndex` ON `AspNetUsers` (`NormalizedEmail`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE UNIQUE INDEX `UserNameIndex` ON `AspNetUsers` (`NormalizedUserName`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    CREATE UNIQUE INDEX `IX_Settlements_DriverId_Day` ON `Settlements` (`DriverId`, `Day`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261220212910_AddIdentityAndSettlements')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261220212910_AddIdentityAndSettlements', '10.0.16');
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221205329_AddImportAliases')
BEGIN
    CREATE TABLE `ImportAliases` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `Kind` varchar(20) NOT NULL,
        `Text` varchar(150) NOT NULL,
        `TargetId` int NOT NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221205329_AddImportAliases')
BEGIN
    CREATE UNIQUE INDEX `IX_ImportAliases_Kind_Text` ON `ImportAliases` (`Kind`, `Text`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261221205329_AddImportAliases')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261221205329_AddImportAliases', '10.0.16');
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261228232653_AddAuditVersionsIdempotency')
BEGIN
    ALTER TABLE `Orders` ADD `Version` int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261228232653_AddAuditVersionsIdempotency')
BEGIN
    CREATE TABLE `AuditLog` (
        `Id` bigint NOT NULL AUTO_INCREMENT,
        `At` datetime(6) NOT NULL,
        `UserName` varchar(128) NOT NULL,
        `Action` varchar(30) NOT NULL,
        `Entity` varchar(30) NOT NULL,
        `EntityId` varchar(50) NOT NULL,
        `Changes` varchar(4000) NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261228232653_AddAuditVersionsIdempotency')
BEGIN
    CREATE TABLE `IdempotencyRecords` (
        `UserName` varchar(128) NOT NULL,
        `Key` varchar(100) NOT NULL,
        `RequestHash` varchar(64) NOT NULL,
        `StatusCode` int NULL,
        `ResponseBody` longtext NULL,
        `CreatedAt` datetime(6) NOT NULL,
        PRIMARY KEY (`UserName`, `Key`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261228232653_AddAuditVersionsIdempotency')
BEGIN
    CREATE INDEX `IX_AuditLog_At` ON `AuditLog` (`At`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261228232653_AddAuditVersionsIdempotency')
BEGIN
    CREATE INDEX `IX_AuditLog_Entity_EntityId` ON `AuditLog` (`Entity`, `EntityId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261228232653_AddAuditVersionsIdempotency')
BEGIN
    CREATE INDEX `IX_IdempotencyRecords_CreatedAt` ON `IdempotencyRecords` (`CreatedAt`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261228232653_AddAuditVersionsIdempotency')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261228232653_AddAuditVersionsIdempotency', '10.0.16');
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261230000726_AddDataProtectionKeys')
BEGIN
    CREATE TABLE `DataProtectionKeys` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `FriendlyName` longtext NULL,
        `Xml` longtext NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20261230000726_AddDataProtectionKeys')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20261230000726_AddDataProtectionKeys', '10.0.16');
END;

COMMIT;

