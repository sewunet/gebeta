// Every text of the site: [English, Amharic]. The build makes one page per language from it.
export const modules = [
  // id, colour on the tray, name, what it does
  ["accounting", "#0f3b5f", ["Accounting", "ሂሳብ"], ["Invoices, journals, banks, budgets and the closing of months and years. VAT at 15% and withholding are worked out as you type the invoice.", "ደረሰኞች፣ የሂሳብ መዝገቦች፣ ባንኮች፣ በጀቶች እና የወርና የዓመት መዝጊያ። 15% ተ.እ.ታ እና ተቀናሽ ግብር ደረሰኙ ሲመዘገብ ይሰላሉ።"]],
  ["payroll", "#d9a441", ["Payroll", "ደመወዝ"], ["Salary slips for everyone in one run, with income tax, pension, overtime, loans and back pay. Staff open their own payslips.", "የሁሉም ሠራተኞች የደመወዝ ወረቀት በአንድ ጊዜ፣ ከገቢ ግብር፣ ጡረታ፣ ትርፍ ሰዓት፣ ብድር እና የኋላ ክፍያ ጋር። ሠራተኞች የራሳቸውን ወረቀት ያያሉ።"]],
  ["hr", "#3d6f99", ["People", "ሰራተኞች"], ["Leave, attendance, per diem, training, appraisals, promotions and separation, following the Labour Proclamation.", "ፈቃድ፣ መገኘት፣ የውሎ አበል፣ ሥልጠና፣ የሥራ ግምገማ፣ ዕድገት እና ስንብት፣ በአሠሪና ሠራተኛ አዋጁ መሠረት።"]],
  ["stock", "#a8741f", ["Stock", "ክምችት"], ["Receipts, issues, transfers and counts for every store, valued by moving average or FIFO, with a reorder list.", "የእያንዳንዱ መጋዘን ገቢ፣ ወጪ፣ ዝውውር እና ቆጠራ፣ በተንቀሳቃሽ አማካይ ወይም በFIFO ዋጋ፣ እንደገና ከሚታዘዙ ዕቃዎች ዝርዝር ጋር።"]],
  ["selling", "#d9a441", ["Sales", "ሽያጭ"], ["Quotations and pro-formas, orders, price lists, customer advances and bid bonds, up to delivery and invoice.", "የዋጋ ማቅረቢያ፣ ትዕዛዝ፣ የዋጋ ዝርዝር፣ የደንበኛ ቅድሚያ እና የጨረታ ዋስትና፣ እስከ ማስረከብና ደረሰኝ ድረስ።"]],
  ["buying", "#0f3b5f", ["Purchasing", "ግዢ"], ["Supplier quotations side by side, tenders, orders with approval, framework agreements and import letters of credit.", "የአቅራቢዎች ዋጋ ንጽጽር፣ ጨረታ፣ ፈቃድ የሚያስፈልጋቸው ትዕዛዞች፣ የስምምነት ማዕቀፍ እና የኤልሲ ክትትል።"]],
  ["manufacturing", "#a8741f", ["Manufacturing", "ማምረቻ"], ["Bills of materials, work orders, job cards, by-products, downtime and machine maintenance, with the real cost per batch.", "የግብዓት ዝርዝር፣ የሥራ ትዕዛዝ፣ የሥራ ካርድ፣ ተረፈ ምርት፣ የማቆሚያ ጊዜ እና የማሽን ጥገና፣ ከእውነተኛ የምርት ወጪ ጋር።"]],
  ["restaurant", "#3d6f99", ["Restaurant", "ምግብ ቤት"], ["A touch till, a kitchen display, QR ordering at the table, cashier shifts and food cost.", "በንክኪ የሚሠራ የሽያጭ መቆጣጠሪያ፣ የኩሽና ስክሪን፣ ከጠረጴዛ በQR ማዘዝ፣ የገንዘብ ያዥ ፈረቃ እና የምግብ ወጪ።"]],
  ["cash", "#d9a441", ["Cash", "ጥሬ ገንዘብ"], ["Cashiers with limits and their own ledger, receipts, payments, petty cash requests and top-ups.", "ገደብና የራሳቸው መዝገብ ያላቸው ገንዘብ ያዦች፣ ገቢ፣ ወጪ፣ የአነስተኛ ወጪ ጥያቄ እና መሙያ።"]],
  ["assets", "#3d6f99", ["Assets", "ቋሚ ንብረት"], ["A register of what the company owns, monthly depreciation, loans of equipment and disposal.", "የድርጅቱ ንብረት መዝገብ፣ ወርኃዊ የእርጅና ቅናሽ፣ የንብረት ውሰት እና ማስወገድ።"]],
];
export const rules = [
  [["Ethiopian dates and fiscal year", "የኢትዮጵያ ቀንና የበጀት ዓመት"], ["Hamle 1 to Sene 30, with Pagume handled. Show Ethiopian dates, Gregorian dates or both.", "ከሐምሌ 1 እስከ ሰኔ 30፣ ጳጉሜንም ጨምሮ። የኢትዮጵያ፣ የጎርጎርዮስ ወይም ሁለቱንም ቀኖች ያሳያል።"]],
  [["VAT and withholding", "ተ.እ.ታ እና ተቀናሽ ግብር"], ["15% VAT, 3% withholding above the limits for goods and services, numbered withholding receipts and monthly reports.", "15% ተ.እ.ታ፣ ለዕቃና ለአገልግሎት ከተወሰነው መጠን በላይ 3% ተቀናሽ ግብር፣ ቁጥር ያለው የተቀናሽ ደረሰኝ እና ወርኃዊ ሪፖርት።"]],
  [["Leave and overtime", "ፈቃድና ትርፍ ሰዓት"], ["Annual leave from 16 working days, and overtime at 1.5, 1.75, 2 and 2.5 times, as the Labour Proclamation sets out.", "ከ16 የሥራ ቀናት የሚጀምር የዓመት ፈቃድ እና 1.5፣ 1.75፣ 2 እና 2.5 እጥፍ የትርፍ ሰዓት ክፍያ፣ በአዋጁ መሠረት።"]],
  [["Rates with dates", "ቀን ያላቸው ተመኖች"], ["When a tax table changes, the new one starts on its date. Back pay still uses the table of the month it belongs to.", "የግብር ሠንጠረዥ ሲቀየር አዲሱ ከተወሰነው ቀን ይጀምራል። የኋላ ክፍያ የዚያን ወር ሠንጠረዥ ይጠቀማል።"]],
];
export const restaurant = [
  ["Cash, card, Telebirr, CBE Birr, transfer or credit, and one bill split between guests", "ጥሬ ገንዘብ፣ ካርድ፣ ቴሌብር፣ ሲቢኢ ብር፣ ዝውውር ወይም ዱቤ፣ እንዲሁም ሂሳብ ለእንግዶች መከፋፈል"],
  ["Fasting days known from the Orthodox calendar, with fasting dishes shown first", "የኦርቶዶክስ የጾም ቀናትን ያውቃል፤ የጾም ምግቦችን ያስቀድማል"],
  ["Tickets go to the right station: kitchen, bar or buna", "ትዕዛዙ ወደ ትክክለኛው ቦታ ይሄዳል፦ ኩሽና፣ ባር ወይም ቡና"],
  ["Guests scan a code at the table and order in their language", "እንግዶች በጠረጴዛው ላይ ያለውን ኮድ አንብበው በቋንቋቸው ያዛሉ"],
  ["Each shift is counted, closed and posted to the books", "እያንዳንዱ ፈረቃ ተቆጥሮ ይዘጋል፤ ወደ ሂሳብ መዝገብ ይገባል"],
];
export const steps = [
  [["Payroll alone", "ደመወዝ ብቻ"], ["You type the days worked. Gebeta prints the slips and prepares the journal.", "የተሠሩትን ቀናት ይመዘግባሉ። ገበታ ወረቀቶቹንና የሂሳብ መዝገቡን ያዘጋጃል።"], ["payroll"]],
  [["Add People", "ሰራተኞችን ይጨምሩ"], ["Days worked now come from attendance and leave.", "የተሠሩት ቀናት ከመገኘትና ከፈቃድ ይመጣሉ።"], ["payroll", "hr"]],
  [["Add Accounting", "ሂሳብን ይጨምሩ"], ["The payroll journal posts itself when you submit the slips.", "ወረቀቶቹ ሲቀርቡ የደመወዙ ሂሳብ በራሱ ይመዘገባል።"], ["payroll", "hr", "accounting"]],
];
export const questions = [
  [["Can we keep our data on our own server?", "መረጃችንን በራሳችን ሰርቨር ማስቀመጥ እንችላለን?"], ["Yes. Gebeta installs on a server you choose, including one in your own building. Computers, tablets and phones use it through the browser.", "አዎ። ገበታ እርስዎ በመረጡት ሰርቨር ላይ ይጫናል፣ በራስዎ ሕንፃ ውስጥ ቢሆንም። ኮምፒውተር፣ ታብሌትና ስልክ በብራውዘር ይጠቀሙበታል።"]],
  [["Does it issue fiscal receipts?", "የፊስካል ደረሰኝ ያወጣል?"], ["Not yet. Tax receipts still come from your sales register machine, and the cashier records their number in Gebeta. It is not connected to the machine or to the e-invoicing system today.", "ገና አይደለም። የግብር ደረሰኝ ከሽያጭ መመዝገቢያ ማሽንዎ ይወጣል፤ ገንዘብ ያዡ ቁጥሩን በገበታ ይመዘግባል። እስካሁን ከማሽኑ ወይም ከኤሌክትሮኒክ ደረሰኝ ሥርዓት ጋር አልተገናኘም።"]],
  [["Does it check Telebirr payments?", "የቴሌብር ክፍያን ያረጋግጣል?"], ["The cashier checks that the money arrived. Gebeta asks for the transaction number and refuses one that has been used before.", "ገንዘቡ መግባቱን ገንዘብ ያዡ ያረጋግጣል። ገበታ የግብይት ቁጥሩን ይጠይቃል፤ ከዚህ በፊት የተጠቀሙበትን አይቀበልም።"]],
  [["We use ERPNext. Can we move?", "ERPNext እንጠቀማለን። መቀየር እንችላለን?"], ["Yes, module by module. A migration tool brings data over from ERPNext, and both systems can run side by side until you trust the figures.", "አዎ፣ ክፍል በክፍል። የማዛወሪያ መሣሪያው መረጃውን ከERPNext ያመጣል፤ ቁጥሮቹን እስኪያምኑ ድረስ ሁለቱ ጎን ለጎን ይሠራሉ።"]],
  [["Who can see salaries?", "ደመወዝን ማን ማየት ይችላል?"], ["Only people whose role allows it. Each user has roles, and changes to documents are kept in a history.", "ሚናው የሚፈቅድለት ሰው ብቻ። እያንዳንዱ ተጠቃሚ ሚና አለው፤ በሰነዶች ላይ የተደረጉ ለውጦች በታሪክ ይቀመጣሉ።"]],
];
// Counted in the project, never estimated. Screens, documents and tests: counted on 18 December 2026. Texts and modules: counted by the build.
export const stats = [
  ["modules", ["modules that work alone or together", "ለብቻ ወይም አብረው የሚሠሩ ክፍሎች"]],
  [148, ["screens for computer, tablet and phone", "ለኮምፒውተር፣ ለታብሌትና ለስልክ የሚሆኑ ስክሪኖች"]],
  ["texts", ["screen texts, each in Amharic and English", "የስክሪን ጽሑፎች፣ ሁሉም በአማርኛና በእንግሊዝኛ"]],
  [25, ["documents ready to print, from payslip to waybill", "ለህትመት የተዘጋጁ ሰነዶች፣ ከደመወዝ ወረቀት እስከ ጭነት ሰነድ"]],
  [842, ["automatic tests that run on every change", "በእያንዳንዱ ለውጥ ላይ የሚሠሩ ራስ ሰር ሙከራዎች"]],
];
// Screens of the tour: picture, module name, what to look at.
export const tour = [
  ["payroll", ["Payroll", "ደመወዝ"], ["259 salary slips of one month, with deductions and net pay worked out. Before you submit, Gebeta lists what looks wrong and compares the month with the last one.", "የአንድ ወር 259 የደመወዝ ወረቀቶች፣ ተቀናሽና የተጣራ ክፍያ ተሰልተው። ከማስገባትዎ በፊት ገበታ ስህተት የሚመስለውን ይዘረዝራል፤ ወሩንም ካለፈው ጋር ያወዳድራል።"]],
  ["books", ["Accounting", "ሂሳብ"], ["Invoices, stock, payroll and cash post their own journals, so profit and loss is ready whenever you open it.", "ደረሰኝ፣ ክምችት፣ ደመወዝና ጥሬ ገንዘብ ሂሳባቸውን በራሳቸው ይመዘግባሉ፤ የትርፍና ኪሳራ ሪፖርት ሲከፍቱት ዝግጁ ነው።"]],
  ["stock", ["Stock", "ክምችት"], ["What each store holds, what is promised to orders, and what it is worth on any date.", "እያንዳንዱ መጋዘን ያለው፣ ለትዕዛዝ የተያዘው እና በማንኛውም ቀን ያለው ዋጋ።"]],
  ["sales", ["Sales", "ሽያጭ"], ["Ordered, delivered and invoiced side by side, with the best customers and the quotations won.", "የታዘዘ፣ የተረከበና ደረሰኝ የተቆረጠለት ጎን ለጎን፣ ከዋና ደንበኞችና ከተሳኩ የዋጋ ማቅረቢያዎች ጋር።"]],
  ["factory", ["Manufacturing", "ማምረቻ"], ["One work order: bags made, the planned cost and what materials and machines really cost.", "አንድ የሥራ ትዕዛዝ፦ የተመረተው፣ የታቀደው ወጪ እና የግብዓትና የማሽን እውነተኛ ወጪ።"]],
  ["till", ["Till", "የሽያጭ መቆጣጠሪያ"], ["Every table at a glance: free, waiting, ready to serve or asked for the bill.", "ሁሉም ጠረጴዛ በአንድ እይታ፦ ክፍት፣ በመጠበቅ ላይ፣ ለማቅረብ ዝግጁ ወይም ሂሳብ የተሰጠው።"]],
  ["kitchen", ["Kitchen display", "የኩሽና ስክሪን"], ["Tickets with their waiting time, changes in red, and the total of each dish still to cook.", "ትዕዛዞች ከመቆያ ጊዜያቸው ጋር፣ ለውጦች በቀይ፣ እና ገና የሚበስለው የእያንዳንዱ ምግብ ድምር።"]],
];
// The order to try: dishes of the demo menu with their price before service charge and VAT.
export const dishes = [[["Doro wot", "ዶሮ ወጥ"], 450], [["Beef tibs", "የበሬ ጥብስ"], 380], [["Shiro", "ሽሮ"], 160], [["Beyaynetu", "በያይነቱ"], 220], [["Key wot", "ቀይ ወጥ"], 320], [["Coffee", "ቡና"], 30]];
export const t = {
  tourH: ["Look inside", "ውስጡን ይመልከቱ"], tourP: ["Real screens from the demonstration company. Choose one, or press a picture to see it large.", "ከማሳያ ድርጅቱ የተወሰዱ እውነተኛ ስክሪኖች። አንዱን ይምረጡ ወይም ምስሉን ተጭነው በትልቁ ይመልከቱ።"], enlarge: ["See it large", "በትልቁ ይመልከቱ"], close: ["Close", "ዝጋ"],
  tryH: ["Take an order yourself", "ራስዎ ትዕዛዝ ይቀበሉ"], tryP: ["Tap a few dishes, send them to the kitchen, then take the payment and watch it reach the books.", "ጥቂት ምግቦችን ይንኩ፣ ወደ ኩሽና ይላኩ፣ ከዚያ ክፍያውን ተቀብለው ወደ ሂሳብ መዝገብ ሲገባ ይመልከቱ።"],
  waiter: ["Waiter, table 4", "አስተናጋጅ፣ ጠረጴዛ 4"], cook: ["Kitchen", "ኩሽና"], books: ["Books", "የሂሳብ መዝገብ"], emptyOrder: ["Tap a dish to start the order.", "ትዕዛዙን ለመጀመር ምግብ ይንኩ።"], emptyCook: ["No tickets.", "ትዕዛዝ የለም።"], emptyBooks: ["Nothing posted yet.", "ገና የተመዘገበ የለም።"],
  send: ["Send to the kitchen", "ወደ ኩሽና ላክ"], start: ["Start cooking", "ማብሰል ጀምር"], ready: ["Ready", "ዝግጁ"], pay: ["Take payment", "ክፍያ ተቀበል"], again: ["Start again", "እንደገና ጀምር"], total: ["Total with service charge and VAT", "ድምር ከአገልግሎት ክፍያና ተ.እ.ታ ጋር"], stCook: ["In the kitchen", "በኩሽና"], stReady: ["Ready to serve", "ለማቅረብ ዝግጁ"], stPaid: ["Paid in cash", "በጥሬ ገንዘብ ተከፍሏል"],
  aCash: ["Cash", "ጥሬ ገንዘብ"], aSales: ["Sales", "ሽያጭ"], aService: ["Service charge 10%", "የአገልግሎት ክፍያ 10%"], aVat: ["VAT 15%", "ተ.እ.ታ 15%"], tryNote: ["A small model of Gebeta that runs on this page. In Gebeta the books are posted when the cashier closes the shift.", "በዚህ ገጽ ላይ ብቻ የሚሠራ ትንሽ ናሙና። በገበታ ሂሳቡ የሚመዘገበው ገንዘብ ያዡ ፈረቃውን ሲዘጋ ነው።"],
  phoneH: ["The phone is enough", "ስልክ ብቻ ይበቃል"], phoneP: ["Staff open their payslips and ask for leave. Waiters see their tables and take orders. Nothing to install: it opens in the browser.", "ሠራተኞች የደመወዝ ወረቀታቸውን ያያሉ፣ ፈቃድ ይጠይቃሉ። አስተናጋጆች ጠረጴዛቸውን ያያሉ፣ ትዕዛዝ ይቀበላሉ። የሚጫን ነገር የለም፤ በብራውዘር ይከፈታል።"], phone1: ["A payslip", "የደመወዝ ወረቀት"], phone2: ["The till on a waiter's phone", "በአስተናጋጅ ስልክ ላይ"], statsH: ["Gebeta in numbers", "ገበታ በቁጥር"],
  title: ["Gebeta ERP", "ገበታ ኢአርፒ"],
  description: ["Business software for Ethiopian companies: accounting, payroll, HR, stock, sales, purchasing, manufacturing, restaurant, cash and assets, in Amharic and English.", "ለኢትዮጵያ ድርጅቶች የተሠራ የሥራ ሶፍትዌር፦ ሂሳብ፣ ደመወዝ፣ ሰራተኞች፣ ክምችት፣ ሽያጭ፣ ግዢ፣ ማምረቻ፣ ምግብ ቤት፣ ጥሬ ገንዘብ እና ቋሚ ንብረት፣ በአማርኛና በእንግሊዝኛ።"],
  brand: ["Gebeta", "ገበታ"], menu: ["Main", "ዋና"],
  navModules: ["Modules", "ክፍሎች"], navRules: ["Ethiopian rules", "የኢትዮጵያ ሕጎች"], navRest: ["Restaurant", "ምግብ ቤት"], navAsk: ["Questions", "ጥያቄዎች"], navContact: ["Contact", "ያግኙን"], other: ["አማርኛ", "English"],
  h1: ["Business software made for Ethiopia", "ለኢትዮጵያ የተሠራ የሥራ ሶፍትዌር"],
  lead: ["Gebeta is the shared table. Accounting, payroll, stock, people and your restaurant sit around one set of records, in Amharic and English.", "ገበታ ሁሉም የሚጋራው ማዕድ ነው። ሂሳብ፣ ደመወዝ፣ ክምችት፣ ሰራተኞች እና ምግብ ቤትዎ በአንድ መዝገብ ዙሪያ ይሰባሰባሉ፣ በአማርኛና በእንግሊዝኛ።"],
  demo: ["Ask for a demonstration", "ማሳያ ይጠይቁ"], see: ["See the modules", "ክፍሎቹን ይመልከቱ"], today: ["Today is", "ዛሬ"], tray: ["A shared tray with the ten modules of Gebeta as dishes", "አሥሩን የገበታ ክፍሎች እንደ ወጥ የያዘ ማዕድ"],
  modulesH: ["Ten modules. Take the ones you need.", "አሥር ክፍሎች። የሚያስፈልግዎትን ይውሰዱ።"], modulesP: ["Each one works alone. Together they pass work to each other, so nothing is typed twice.", "እያንዳንዱ ለብቻው ይሠራል። አብረው ሲሆኑ ሥራውን እርስ በርስ ይቀባበላሉ፤ ምንም ነገር ሁለት ጊዜ አይመዘገብም።"],
  rulesH: ["The tax table is already inside", "የግብር ሠንጠረዡ በውስጡ አለ"], rulesP: ["Type a monthly basic salary and see what Gebeta would put on the slip.", "ወርኃዊ መሠረታዊ ደመወዝ ያስገቡ፤ ገበታ በወረቀቱ ላይ የሚያወጣውን ይመልከቱ።"],
  basic: ["Basic salary in birr", "መሠረታዊ ደመወዝ በብር"], tax: ["Income tax", "የገቢ ግብር"], pension: ["Employee pension, 7%", "የሠራተኛ ጡረታ፣ 7%"], net: ["Net pay", "የተጣራ ክፍያ"], employer: ["The employer also pays 11% pension:", "አሠሪው በተጨማሪ 11% ጡረታ ይከፍላል፦"], birr: ["birr", "ብር"],
  calcNote: ["An estimate for a basic salary with no allowances, on the income tax table in Gebeta (first 2,000 birr exempt). Confirm the rates with your tax adviser.", "ያለ አበል ለመሠረታዊ ደመወዝ ብቻ የተሰላ ግምት፣ በገበታ ባለው የገቢ ግብር ሠንጠረዥ (የመጀመሪያው 2,000 ብር ነፃ)። ተመኖቹን ከግብር አማካሪዎ ጋር ያረጋግጡ።"],
  restH: ["For restaurants, cafés and bars", "ለምግብ ቤት፣ ለካፌ እና ለባር"], restP: ["Waiters take orders on a phone or tablet, the kitchen sees them at once, and the cashier takes payment on a touch screen.", "አስተናጋጆች በስልክ ወይም በታብሌት ትዕዛዝ ይቀበላሉ፣ ኩሽናው ወዲያውኑ ያየዋል፣ ገንዘብ ያዡም በንክኪ ስክሪን ክፍያ ይቀበላል።"],
  stepsH: ["Start small and plug in more", "በትንሹ ይጀምሩ፤ ቀስ በቀስ ይጨምሩ"], askH: ["Questions companies ask", "ድርጅቶች የሚጠይቋቸው"],
  contactH: ["See it with your own figures", "በራስዎ ቁጥሮች ይመልከቱት"], contactP: ["Tell us what your company does and which module you would start with. We will show you Gebeta working.", "ድርጅትዎ ምን እንደሚሠራ እና በየትኛው ክፍል መጀመር እንደሚፈልጉ ይንገሩን። ገበታ ሲሠራ እናሳይዎታለን።"],
  soon: ["Phone and e-mail will be added here before the site opens.", "ስልክና ኢሜይል ድረ ገጹ ከመከፈቱ በፊት እዚህ ይጨመራሉ።"], phone: ["Phone", "ስልክ"], email: ["E-mail", "ኢሜይል"], telegram: ["Telegram", "ቴሌግራም"], address: ["Address", "አድራሻ"],
  sample: ["Screens show a made-up demonstration company.", "ስክሪኖቹ የሚያሳዩት ለማሳያ የተፈጠረ ድርጅት ነው።"], by: ["Gebeta is made by", "ገበታ የተሠራው በ"],
};
