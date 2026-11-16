/* Runs all scripts in order with sqlcmd (SQLCMD mode):
   sqlcmd -S YOUR_SERVER -E -i Install.sql
   (from the Database folder). In SSMS enable Query > SQLCMD Mode first. */
:on error exit
:r CreateDatabase.sql
USE Rently;
GO
:r Schema\01-Tables.sql
:r Schema\02-Indexes-Triggers-Views.sql
:r Seed\01-Seed.sql
:r Seed\02-Arabic.sql
:r UpgradeScripts\004-case-replies.sql
