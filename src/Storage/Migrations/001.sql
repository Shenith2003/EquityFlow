-- One authoritative journal. Cash postings, lots and holdings are deterministic projections.
-- Decimal columns use strict TEXT so SQLite never coerces them into REAL.
CREATE TABLE Settings (
    Key TEXT PRIMARY KEY,
    Value TEXT NOT NULL
) STRICT;
CREATE TABLE Portfolios (
    Id TEXT PRIMARY KEY,
    Name TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(Name))>0),
    Virtual INTEGER NOT NULL CHECK (Virtual IN (0,1)),
    Strategy TEXT NOT NULL,
    UNIQUE (Name,Virtual)
) STRICT;
CREATE TABLE Accounts (
    Id TEXT PRIMARY KEY,
    Name TEXT NOT NULL COLLATE NOCASE UNIQUE CHECK(length(trim(Name))>0),
    Broker TEXT NOT NULL,
    Reference TEXT NOT NULL,
    Active INTEGER NOT NULL CHECK(Active IN (0,1))
) STRICT;
-- A code can exist before company details are known (e.g. a new index price).
CREATE TABLE Symbols (
    Code TEXT PRIMARY KEY COLLATE NOCASE CHECK(length(trim(Code))>0)
) STRICT;
CREATE TABLE Securities (
    Id TEXT PRIMARY KEY,
    Code TEXT NOT NULL COLLATE NOCASE UNIQUE REFERENCES Symbols(Code),
    Name TEXT NOT NULL,
    Sector TEXT NOT NULL,
    Class TEXT NOT NULL,
    Exchange TEXT NOT NULL,
    Notes TEXT NOT NULL,
    Tags TEXT NOT NULL
) STRICT;
CREATE TABLE Prices (
    Id TEXT PRIMARY KEY,
    Code TEXT NOT NULL COLLATE NOCASE REFERENCES Symbols(Code),
    Date TEXT NOT NULL,
    Close TEXT NOT NULL,
    Source TEXT NOT NULL CHECK(length(trim(Source))>0),
    Open TEXT, High TEXT, Low TEXT, Volume TEXT, MarketCap TEXT,
    UNIQUE (Code,Date)
) STRICT;
CREATE INDEX PriceTime ON Prices(Date);
CREATE TABLE Schedules (
    Id TEXT PRIMARY KEY,
    AccountId TEXT NOT NULL REFERENCES Accounts(Id),
    Date TEXT NOT NULL,
    BuyRate TEXT NOT NULL,
    SellRate TEXT NOT NULL,
    Minimum TEXT NOT NULL,
    Fixed TEXT NOT NULL,
    DayRate TEXT
) STRICT;
CREATE UNIQUE INDEX ScheduleDay ON Schedules(AccountId,substr(Date,1,10));
CREATE TABLE Entries (
    Sequence INTEGER PRIMARY KEY AUTOINCREMENT,
    Id TEXT NOT NULL UNIQUE,
    PortfolioId TEXT NOT NULL REFERENCES Portfolios(Id),
    AccountId TEXT NOT NULL REFERENCES Accounts(Id),
    ToAccountId TEXT REFERENCES Accounts(Id),
    Kind TEXT NOT NULL,
    State TEXT NOT NULL,
    Date TEXT NOT NULL,
    Ordered TEXT,
    Settlement TEXT,
    Code TEXT COLLATE NOCASE REFERENCES Symbols(Code),
    NewCode TEXT COLLATE NOCASE REFERENCES Symbols(Code),
    Quantity TEXT NOT NULL,
    Price TEXT NOT NULL,
    Fee TEXT NOT NULL,
    OtherFee TEXT NOT NULL,
    Amount TEXT NOT NULL,
    Tax TEXT NOT NULL,
    Received TEXT,
    ToBank INTEGER NOT NULL CHECK(ToBank IN (0,1)),
    Ratio TEXT NOT NULL,
    Basis TEXT NOT NULL,
    Eligible TEXT,
    Announcement TEXT,
    ExDate TEXT,
    RecordDate TEXT,
    Due TEXT,
    Category TEXT NOT NULL,
    Reference TEXT NOT NULL,
    Contract TEXT NOT NULL,
    ParentId TEXT REFERENCES Entries(Id) CHECK(ParentId <> Id),
    Notes TEXT NOT NULL,
    Attachment TEXT NOT NULL,
    ImportKey TEXT NOT NULL,
    CHECK(ToAccountId <> AccountId)
) STRICT;
CREATE UNIQUE INDEX ImportIdentity ON Entries(PortfolioId,AccountId,ImportKey) WHERE ImportKey <> '';
CREATE INDEX TimeLine ON Entries(Date,Sequence);
CREATE INDEX PortfolioLedger ON Entries(PortfolioId,AccountId,Date);
CREATE INDEX BrokerLedger ON Entries(AccountId,Date);
CREATE INDEX DestinationLedger ON Entries(ToAccountId,Date) WHERE ToAccountId IS NOT NULL;
CREATE INDEX CompanyLedger ON Entries(Code,Date);
CREATE INDEX LinkedEntries ON Entries(ParentId);
CREATE INDEX EntryReference ON Entries(Reference) WHERE Reference <> '';
CREATE TABLE Items (
    Id TEXT PRIMARY KEY,
    Type TEXT NOT NULL CHECK(length(trim(Type))>0),
    Name TEXT NOT NULL,
    PortfolioId TEXT REFERENCES Portfolios(Id),
    AccountId TEXT REFERENCES Accounts(Id),
    Code TEXT COLLATE NOCASE REFERENCES Symbols(Code),
    Date TEXT, Due TEXT, Value TEXT, Target TEXT,
    Category TEXT NOT NULL,
    Notes TEXT NOT NULL,
    Tags TEXT NOT NULL,
    Link TEXT NOT NULL,
    Attachment TEXT NOT NULL,
    Priority INTEGER NOT NULL,
    Disabled INTEGER NOT NULL CHECK(Disabled IN (0,1))
) STRICT;
CREATE INDEX ItemPage ON Items(Type,PortfolioId,Date);
CREATE INDEX ItemBroker ON Items(AccountId);
CREATE INDEX ItemCode ON Items(Code);
CREATE INDEX ActionDue ON Items(Due) WHERE Disabled = 0;
