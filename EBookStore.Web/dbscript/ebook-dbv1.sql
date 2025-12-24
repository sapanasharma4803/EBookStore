/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET NAMES utf8 */;
/*!50503 SET NAMES utf8mb4 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

CREATE TABLE IF NOT EXISTS `adminuser` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `FullName` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `Email` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `Password` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `LastLogin` datetime(6) DEFAULT NULL,
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB AUTO_INCREMENT=2 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `adminuser` (`Id`, `FullName`, `Email`, `Password`, `IsActive`, `CreatedAt`, `LastLogin`) VALUES
	(1, 'admin', 'admin', '$2a$11$cQOOK6QZvYNZhded6puKu.kf9x/iM0GAnEFrZYw4lbw4H93s9jUSW', 1, '2025-11-10 17:15:29.000000', '2025-12-10 17:21:28.994077');

CREATE TABLE IF NOT EXISTS `book` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `SKU` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `Title` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `Description` varchar(3000) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `Author` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `ISBN` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `Edition` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `PublishedOn` datetime(6) DEFAULT NULL,
  `Language` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `PageCount` int DEFAULT NULL,
  `Slug` varchar(250) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `WeightInGrams` decimal(65,30) DEFAULT NULL,
  `Rating` decimal(65,30) DEFAULT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `IsRestricted` tinyint(1) NOT NULL,
  `PublishedYear` int DEFAULT NULL,
  `TotalReview` int DEFAULT NULL,
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `bookcategory` (
  `BookCategoryId` int NOT NULL AUTO_INCREMENT,
  `BookId` int NOT NULL,
  `CategoryId` int NOT NULL,
  PRIMARY KEY (`BookCategoryId`),
  KEY `IX_bookcategory_BookId` (`BookId`),
  KEY `IX_bookcategory_CategoryId` (`CategoryId`),
  CONSTRAINT `FK_bookcategory_book_BookId` FOREIGN KEY (`BookId`) REFERENCES `book` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_bookcategory_category_CategoryId` FOREIGN KEY (`CategoryId`) REFERENCES `category` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `bookimage` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `BookId` int NOT NULL,
  `ImageUrl` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `IsCover` tinyint(1) NOT NULL,
  `DisplayOrder` int NOT NULL,
  `AltText` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci,
  `ImageType` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci,
  `IsActive` tinyint(1) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_BookImage_BookId` (`BookId`),
  CONSTRAINT `FK_BookImage_book_BookId` FOREIGN KEY (`BookId`) REFERENCES `book` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `bookprice` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `BookId` int NOT NULL,
  `BookType` int DEFAULT NULL,
  `Currency` int NOT NULL,
  `Price` decimal(18,2) NOT NULL,
  `SalePrice` decimal(18,2) NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_bookprice_BookId` (`BookId`),
  CONSTRAINT `FK_bookprice_book_BookId` FOREIGN KEY (`BookId`) REFERENCES `book` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `bookstate` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `BookId` int NOT NULL,
  `StateId` int NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_bookstate_BookId` (`BookId`),
  KEY `IX_bookstate_StateId` (`StateId`),
  CONSTRAINT `FK_bookstate_book_BookId` FOREIGN KEY (`BookId`) REFERENCES `book` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_bookstate_states_StateId` FOREIGN KEY (`StateId`) REFERENCES `states` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `booktag` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `Name` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `BookId` int DEFAULT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_booktag_BookId` (`BookId`),
  CONSTRAINT `FK_booktag_book_BookId` FOREIGN KEY (`BookId`) REFERENCES `book` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `category` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `Name` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `Slug` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `ParentCategoryId` int DEFAULT NULL,
  `IsActive` tinyint(1) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_category_ParentCategoryId` (`ParentCategoryId`),
  CONSTRAINT `FK_category_category_ParentCategoryId` FOREIGN KEY (`ParentCategoryId`) REFERENCES `category` (`Id`)
) ENGINE=InnoDB AUTO_INCREMENT=5 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `category` (`Id`, `Name`, `Slug`, `ParentCategoryId`, `IsActive`) VALUES
	(1, 'History', 'history', NULL, 1),
	(2, 'Fiction', 'fiction', NULL, 1),
	(3, 'Poetry', 'poetry', NULL, 1),
	(4, 'Astronaut', 'astronaut', NULL, 1);

CREATE TABLE IF NOT EXISTS `role` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `Name` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `Description` varchar(1000) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `states` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `Name` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `Code` varchar(10) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `userrole` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `AdminUserId` int NOT NULL,
  `RoleId` int NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_userrole_AdminUserId` (`AdminUserId`),
  KEY `IX_userrole_RoleId` (`RoleId`),
  CONSTRAINT `FK_userrole_adminuser_AdminUserId` FOREIGN KEY (`AdminUserId`) REFERENCES `adminuser` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_userrole_role_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `role` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;


CREATE TABLE IF NOT EXISTS `websitesettings` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `ToEmail` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `FromEmail` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `GeneralEmail` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `Logo` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `Favicon` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `BusinessName` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `StoreURL` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `StoreName` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `PhoneNumber` varchar(15) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `Address` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `RegistrationNumber` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  `GoogleAnalyticsCode` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL,
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB AUTO_INCREMENT=2 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `websitesettings` (`Id`, `ToEmail`, `FromEmail`, `GeneralEmail`, `Logo`, `Favicon`, `BusinessName`, `StoreURL`, `StoreName`, `PhoneNumber`, `Address`, `RegistrationNumber`, `GoogleAnalyticsCode`) VALUES
	(1, 'info@indiastatpublications.com', 'info@indiastatpublications.com', 'info@indiastatpublications.com', '', '', 'indiastatpublications', 'https://www.indiastatpublications.com/', 'indiastatpublications', '+1234567890', '123 Example St, Example City, EX 12345', '123456789', '');

CREATE TABLE IF NOT EXISTS `__efmigrationshistory` (
  `MigrationId` varchar(150) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  `ProductVersion` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL,
  PRIMARY KEY (`MigrationId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `__efmigrationshistory` (`MigrationId`, `ProductVersion`) VALUES
	('20251210105128_EbookV1', '9.0.0'),
	('20251211121613_EbookV2', '9.0.0'),
	('20251224040520_EbookV3', '9.0.0');

/*!40103 SET TIME_ZONE=IFNULL(@OLD_TIME_ZONE, 'system') */;
/*!40101 SET SQL_MODE=IFNULL(@OLD_SQL_MODE, '') */;
/*!40014 SET FOREIGN_KEY_CHECKS=IFNULL(@OLD_FOREIGN_KEY_CHECKS, 1) */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40111 SET SQL_NOTES=IFNULL(@OLD_SQL_NOTES, 1) */;
