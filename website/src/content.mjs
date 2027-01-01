// Every text of the site: [English, Amharic]. The build makes one page per language from it.
export const modules = [
  // id, colour on the tray, name, what it does
  ["accounting", "#0f3b5f", ["Accounting", "ሂሳብ"], ["Invoices, journals, banks, budgets and the closing of months and years. VAT at 15% and withholding are worked out as you type the invoice.", "ደረሰኞች፣ የሂሳብ ምዝገባ፣ ባንክ፣ በጀት እንዲሁም የወርና የዓመት መዝጊያ። 15% ተ.እ.ታ እና ተቀናሽ ግብር ደረሰኙን ሲመዘግቡ ወዲያውኑ ይሰላሉ።"]],
  ["payroll", "#d9a441", ["Payroll", "ደመወዝ"], ["Salary slips for everyone in one run, with income tax, pension, overtime, loans and back pay. Staff open their own payslips.", "የሁሉንም ሠራተኞች ደመወዝ በአንድ ጊዜ ያዘጋጃል፤ የገቢ ግብር፣ ጡረታ፣ የትርፍ ሰዓት ክፍያ፣ ብድር እና ውዝፍ ክፍያን ጨምሮ። ሠራተኞች የደመወዝ መግለጫቸውን ራሳቸው ያያሉ።"]],
  ["hr", "#3d6f99", ["People", "የሰው ኃይል"], ["Leave, attendance, per diem, training, appraisals, promotions and separation, following the Labour Proclamation.", "ፈቃድ፣ የሥራ ሰዓት ቁጥጥር፣ የውሎ አበል፣ ሥልጠና፣ የሥራ አፈጻጸም ምዘና፣ የደረጃ ዕድገት እና የሥራ ስንብት፤ የአሠሪና ሠራተኛ አዋጁን ተከትሎ።"]],
  ["stock", "#a8741f", ["Stock", "ክምችት"], ["Receipts, issues, transfers and counts for every store, valued by moving average or FIFO, with a reorder list.", "የእያንዳንዱን መጋዘን ገቢ፣ ወጪ፣ ዝውውር እና ቆጠራ ይመዘግባል፤ የዕቃውን ዋጋ በአማካይ ወይም በFIFO ያሰላል፤ ሊያልቁ የተቃረቡ ዕቃዎችንም ያሳያል።"]],
  ["selling", "#d9a441", ["Sales", "ሽያጭ"], ["Quotations and pro-formas, orders, price lists, customer advances and bid bonds, up to delivery and invoice.", "ፕሮፎርማ፣ ትዕዛዝ፣ የዋጋ ዝርዝር፣ የደንበኛ ቅድመ ክፍያ እና የጨረታ ማስከበሪያ፤ ዕቃው ተረክቦ ደረሰኝ እስኪቆረጥ ድረስ።"]],
  ["buying", "#0f3b5f", ["Purchasing", "ግዢ"], ["Supplier quotations side by side, tenders, orders with approval, framework agreements and import letters of credit.", "የአቅራቢዎችን ዋጋ ጎን ለጎን ማወዳደር፣ ጨረታ፣ በኃላፊ የሚጸድቅ የግዢ ትዕዛዝ፣ የማዕቀፍ ስምምነት እና ለውጭ ግዢ የባንክ ሌተር ኦፍ ክሬዲት (ኤልሲ)።"]],
  ["manufacturing", "#a8741f", ["Manufacturing", "ማምረቻ"], ["Bills of materials, work orders, job cards, by-products, downtime and machine maintenance, with the real cost per batch.", "የጥሬ ዕቃ ዝርዝር፣ የሥራ ትዕዛዝ፣ የሥራ ካርድ፣ ተረፈ ምርት፣ ማሽን የቆመበት ጊዜ እና ጥገና፤ የእያንዳንዱ ምርት ትክክለኛ ወጪ ጭምር።"]],
  ["restaurant", "#3d6f99", ["Restaurant", "ምግብ ቤት"], ["A touch till, a kitchen display, QR ordering at the table, cashier shifts and food cost.", "በንክኪ የሚሠራ የሽያጭ ስክሪን፣ የኩሽና ስክሪን፣ ከጠረጴዛ ላይ በQR ማዘዝ፣ የካሸር ፈረቃ እና የምግብ ወጪ ስሌት።"]],
  ["cash", "#d9a441", ["Cash", "ጥሬ ገንዘብ"], ["Cashiers with limits and their own ledger, receipts, payments, petty cash requests and top-ups.", "እያንዳንዱ ካሸር የራሱ መዝገብና የገንዘብ ገደብ አለው። ገቢ፣ ወጪ፣ የአነስተኛ ወጪ (ፔቲ ካሽ) ጥያቄ እና መተኪያ ይመዘገባሉ።"]],
  ["assets", "#3d6f99", ["Assets", "ቋሚ ንብረት"], ["A register of what the company owns, monthly depreciation, loans of equipment and disposal.", "የድርጅቱ ንብረት መዝገብ፣ ወርኃዊ የእርጅና ተቀናሽ፣ በውሰት የተሰጡ ዕቃዎች እና ንብረት ማስወገድ።"]],
  ["documents", "#0f3b5f", ["Letters", "መዝገብ ቤት"], ["Incoming letters registered, dispatched and followed to whoever has them; outgoing letters and memos approved, signed, stamped and numbered, with a QR code to check them.", "የሚመጡ ደብዳቤዎች ይመዘገባሉ፣ ይመራሉ፣ ማን ጋር እንዳሉም ይታወቃል። የሚወጡ ደብዳቤዎችና ማስታወሻዎች ይጸድቃሉ፣ ይፈረማሉ፣ ማህተም ይደረግባቸዋል፣ ቁጥር ይሰጣቸዋል፤ ትክክለኛነታቸውም በQR ኮድ ይረጋገጣል።"]],
  ["fleet", "#a8741f", ["Fleet", "ተሽከርካሪ"], ["Vehicles and their papers, drivers, fuel, services, trips with approval, GPS tracking and what each vehicle costs a kilometre.", "ተሽከርካሪዎችና ሰነዶቻቸው (ቦሎ፣ ኢንሹራንስ)፣ አሽከርካሪዎች፣ ነዳጅ፣ ጥገና፣ በኃላፊ የሚጸድቅ ጉዞ፣ የጂፒኤስ ክትትል እና የእያንዳንዱ ተሽከርካሪ የኪሎሜትር ወጪ።"]],
  ["sugar", "#3d6f99", ["Sugar estate", "ስኳር"], ["Cane fields and their crops, job cards, irrigation, the weighbridge, outgrowers and their payment, the daily mill report and sugar sold under allocation.", "የአገዳ ማሳዎችና ሰብሎቻቸው፣ የማሳ ሥራ ካርድ፣ መስኖ፣ ሚዛን፣ የአገዳ አምራቾችና ክፍያቸው፣ የፋብሪካው ዕለታዊ ሪፖርት እና በድልድል የሚሸጥ ስኳር።"]],
  ["savings", "#d9a441", ["Savings and loans", "ቁጠባና ብድር"], ["Members, savings, loans with guarantors, the collection sheet, portfolio at risk with the National Bank's provisioning, shares and dividends.", "አባላት፣ ቁጠባ፣ በዋስ የሚሰጥ ብድር፣ የክፍያ መሰብሰቢያ ዝርዝር፣ በብሔራዊ ባንክ መመሪያ መሠረት የብድር ስጋትና መጠባበቂያ፣ አክሲዮንና የትርፍ ክፍፍል።"]],
];
export const rules = [
  [["Ethiopian dates and fiscal year", "የኢትዮጵያ ዘመን አቆጣጠርና የበጀት ዓመት"], ["Hamle 1 to Sene 30, with Pagume handled. Show Ethiopian dates, Gregorian dates or both.", "የበጀት ዓመቱ ከሐምሌ 1 እስከ ሰኔ 30 ነው፤ ጳጉሜንም በትክክል ይቆጠራል። ቀኖችን በኢትዮጵያ፣ በአውሮፓ ወይም በሁለቱም አቆጣጠር ማየት ይቻላል።"]],
  [["VAT and withholding", "ተ.እ.ታ እና ተቀናሽ ግብር"], ["15% VAT, 3% withholding above the limits for goods and services, numbered withholding receipts and monthly reports.", "15% ተ.እ.ታ፣ የዕቃና የአገልግሎት ክፍያ ከተወሰነው መጠን ሲበልጥ 3% ተቀናሽ ግብር፣ ተከታታይ ቁጥር ያለው የተቀናሽ ግብር ደረሰኝ እና ወርኃዊ ሪፖርት።"]],
  [["Leave and overtime", "ፈቃድና የትርፍ ሰዓት ክፍያ"], ["Annual leave from 16 working days, and overtime at 1.5, 1.75, 2 and 2.5 times, as the Labour Proclamation sets out.", "በአሠሪና ሠራተኛ አዋጁ መሠረት ከ16 የሥራ ቀናት የሚጀምር የዓመት ፈቃድ፣ እንዲሁም 1.5፣ 1.75፣ 2 እና 2.5 እጥፍ የትርፍ ሰዓት ክፍያ።"]],
  [["Rates with dates", "ከሚጸናበት ቀን ጋር የተመዘገበ ተመን"], ["When a tax table changes, the new one starts on its date. Back pay still uses the table of the month it belongs to.", "የግብር ተመን ሲለወጥ አዲሱ ከሚጸናበት ቀን ጀምሮ ይሠራል። ውዝፍ ክፍያ ግን የሚሰላው ክፍያው በሚመለከተው ወር በነበረው ተመን ነው።"]],
];
export const restaurant = [
  ["Cash, card, Telebirr, CBE Birr, transfer or credit, and one bill split between guests", "በጥሬ ገንዘብ፣ በካርድ፣ በቴሌብር፣ በሲቢኢ ብር፣ በባንክ ዝውውር ወይም በዱቤ መክፈል፤ አንዱን ሂሳብ ለብዙ እንግዶች ማካፈልም ይቻላል"],
  ["Fasting days known from the Orthodox calendar, with fasting dishes shown first", "የኦርቶዶክስ ተዋሕዶ የጾም ቀናትን ያውቃል፤ በጾም ቀን የጾም ምግቦችን አስቀድሞ ያሳያል"],
  ["Tickets go to the right station: kitchen, bar or buna", "እያንዳንዱ ትዕዛዝ ወደሚዘጋጅበት ቦታ በቀጥታ ይደርሳል፦ ወደ ኩሽና፣ ወደ ባር ወይም ወደ ቡና"],
  ["Guests scan a code at the table and order in their language", "እንግዶች ጠረጴዛው ላይ ያለውን QR ኮድ በስልካቸው አንብበው በሚፈልጉት ቋንቋ ያዛሉ"],
  ["Each shift is counted, closed and posted to the books", "በየፈረቃው መጨረሻ ገንዘቡ ይቆጠራል፣ ፈረቃው ይዘጋል፣ ሽያጩም ወደ ሂሳብ መዝገብ ይገባል"],
];
export const steps = [
  [["Payroll alone", "ደመወዝ ብቻ"], ["You type the days worked. Gebeta prints the slips and prepares the journal.", "የተሠራባቸውን ቀናት እርስዎ ይመዘግባሉ። ገበታ የደመወዝ መግለጫዎቹን ያትማል፤ የሂሳብ ምዝገባውንም ያዘጋጃል።"], ["payroll"]],
  [["Add People", "የሰው ኃይልን ይጨምሩ"], ["Days worked now come from attendance and leave.", "የተሠራባቸው ቀናት ከሥራ ሰዓት ቁጥጥርና ከፈቃድ መዝገብ በቀጥታ ይመጣሉ።"], ["payroll", "hr"]],
  [["Add Accounting", "ሂሳብን ይጨምሩ"], ["The payroll journal posts itself when you submit the slips.", "የደመወዝ መግለጫዎቹን ሲያጸድቁ ሂሳቡ ወዲያውኑ በራሱ ይመዘገባል።"], ["payroll", "hr", "accounting"]],
];
export const questions = [
  [["Can we keep our data on our own server?", "መረጃችን በራሳችን ሰርቨር ላይ መቀመጥ ይችላል?"], ["Yes. Gebeta installs on a server you choose, including one in your own building. Computers, tablets and phones use it through the browser.", "አዎ። ገበታ እርስዎ በሚመርጡት ሰርቨር ላይ ይጫናል፤ ሰርቨሩ በራስዎ ሕንፃ ውስጥ ሊሆን ይችላል። ከኮምፒውተር፣ ከታብሌት ወይም ከስልክ በብራውዘር ይጠቀሙበታል።"]],
  [["Does it issue fiscal receipts?", "የፊስካል ደረሰኝ ይቆርጣል?"], ["Not yet. Tax receipts still come from your sales register machine, and the cashier records their number in Gebeta. It is not connected to the machine or to the e-invoicing system today.", "ገና አይቆርጥም። የግብር ደረሰኙ እንደ ቀድሞው ከሽያጭ መመዝገቢያ ማሽንዎ ይወጣል፤ ካሸሩ የደረሰኙን ቁጥር ገበታ ላይ ይመዘግባል። ገበታ እስካሁን ከማሽኑም ሆነ ከኤሌክትሮኒክ ደረሰኝ ሥርዓቱ ጋር አልተገናኘም።"]],
  [["Does it check Telebirr payments?", "የቴሌብር ክፍያ መድረሱን ያረጋግጣል?"], ["The cashier checks that the money arrived. Gebeta asks for the transaction number and refuses one that has been used before.", "ገንዘቡ መድረሱን የሚያረጋግጠው ካሸሩ ነው። ገበታ የግብይት ቁጥሩን ይጠይቃል፤ ከዚህ በፊት ጥቅም ላይ የዋለ ቁጥር ከሆነ አይቀበልም።"]],
  [["We use ERPNext. Can we move?", "አሁን ERPNext እንጠቀማለን። ወደ ገበታ መዛወር እንችላለን?"], ["Yes, module by module. A migration tool brings data over from ERPNext, and both systems can run side by side until you trust the figures.", "አዎ፣ አንድ በአንድ ሞጁል። የማዛወሪያው መሣሪያ መረጃዎን ከERPNext ያመጣል፤ ቁጥሮቹ ትክክል መሆናቸውን እስኪያረጋግጡ ድረስ ሁለቱን ሥርዓቶች ጎን ለጎን መጠቀም ይችላሉ።"]],
  [["Who can see salaries?", "የሠራተኞችን ደመወዝ ማን ማየት ይችላል?"], ["Only people whose role allows it. Each user has roles, and changes to documents are kept in a history.", "ፈቃድ የተሰጠው ሰው ብቻ። እያንዳንዱ ተጠቃሚ የሥራ ድርሻው የሚፈቅድለትን ብቻ ያያል፤ በሰነዶች ላይ የተደረገ ለውጥም በታሪክ መዝገብ ይቀመጣል።"]],
];
// Counted in the project, never estimated; texts and modules are counted by the build. Counted on 29 December 2026:
// - screens: the page components web/src/app/router.tsx loads (distinct file and export), less the 21 print layouts;
// - documents: the 21 print layouts (/print/…) and the 7 screens that print themselves (payslip, withholding receipt,
//   vouchers, party statement, passbook, restaurant receipt, table cards);
// - tests: every test of tests/ (dotnet test, 989) and of web/ (vitest, 136).
export const stats = [
  ["modules", ["modules that work alone or together", "ለብቻቸውም ሆነ ተቀናጅተው የሚሠሩ ሞጁሎች"]],
  [258, ["screens for computer, tablet and phone", "በኮምፒውተር፣ በታብሌትና በስልክ የሚሠሩ ገጾች"]],
  ["texts", ["screen texts, each in Amharic and English", "በአማርኛና በእንግሊዝኛ የተዘጋጁ የገጽ ጽሑፎች"]],
  [28, ["documents ready to print, from payslip to waybill", "ለማተም ዝግጁ የሆኑ የሰነድ ዓይነቶች፣ ከደመወዝ መግለጫ እስከ የጭነት ሰነድ"]],
  [1125, ["automatic tests that run on every change", "ሶፍትዌሩ በተለወጠ ቁጥር በራሳቸው የሚሠሩ ፍተሻዎች"]],
];
// Screens of the tour: picture, module name, what to look at.
export const tour = [
  ["payroll", ["Payroll", "ደመወዝ"], ["259 salary slips of one month, with deductions and net pay worked out. Before you submit, Gebeta lists what looks wrong and compares the month with the last one.", "የአንድ ወር 259 የደመወዝ መግለጫዎች፤ ተቀናሹና የተጣራው ክፍያ ተሰልቶ። ከማጽደቅዎ በፊት ገበታ ስህተት የሚመስሉትን ይዘረዝራል፤ ወሩንም ካለፈው ወር ጋር ያወዳድራል።"]],
  ["books", ["Accounting", "ሂሳብ"], ["Invoices, stock, payroll and cash post their own journals, so profit and loss is ready whenever you open it.", "ከደረሰኝ፣ ከክምችት፣ ከደመወዝና ከጥሬ ገንዘብ የሚመጣው ሂሳብ በራሱ ይመዘገባል፤ ስለዚህ የትርፍና ኪሳራ ሪፖርቱ ሁልጊዜ ዝግጁ ነው።"]],
  ["stock", ["Stock", "ክምችት"], ["What each store holds, what is promised to orders, and what it is worth on any date.", "በእያንዳንዱ መጋዘን ያለው የዕቃ መጠን፣ ለትዕዛዝ የተያዘው፣ እና በመረጡት ቀን የነበረው ዋጋ።"]],
  ["sales", ["Sales", "ሽያጭ"], ["Ordered, delivered and invoiced side by side, with the best customers and the quotations won.", "የታዘዘው፣ የተረከበውና ደረሰኝ የተቆረጠለት ጎን ለጎን፤ ዋና ዋና ደንበኞችና ተቀባይነት ያገኙ ፕሮፎርማዎች ጭምር።"]],
  ["factory", ["Manufacturing", "ማምረቻ"], ["One work order: bags made, the planned cost and what materials and machines really cost.", "አንድ የሥራ ትዕዛዝ፦ የተመረተው ብዛት፣ የታቀደው ወጪ፣ እና ጥሬ ዕቃውና ማሽኑ በትክክል ያስወጡት።"]],
  ["till", ["Till", "የሽያጭ ስክሪን"], ["Every table at a glance: free, waiting, ready to serve or asked for the bill.", "የሁሉንም ጠረጴዛዎች ሁኔታ በአንድ እይታ ያሳያል፦ ባዶ፣ ምግብ የሚጠብቅ፣ ምግቡ የደረሰለት ወይም ሂሳብ የተሰጠው።"]],
  ["kitchen", ["Kitchen display", "የኩሽና ስክሪን"], ["Tickets with their waiting time, changes in red, and the total of each dish still to cook.", "እያንዳንዱ ትዕዛዝ ምን ያህል ጊዜ እንደቆየ፣ በቀይ የተለዩ ለውጦች፣ እና ገና ያልተዘጋጁ ምግቦች ጠቅላላ ብዛት።"]],
];
// The order to try: dishes of the demo menu with their price before service charge and VAT.
export const dishes = [[["Doro wot", "ዶሮ ወጥ"], 450], [["Beef tibs", "የበሬ ጥብስ"], 380], [["Shiro", "ሽሮ"], 160], [["Beyaynetu", "በያይነቱ"], 220], [["Key wot", "ቀይ ወጥ"], 320], [["Coffee", "ቡና"], 30]];
export const t = {
  tourH: ["Look inside", "ገበታን ከውስጥ ይመልከቱ"], tourP: ["Real screens from the demonstration company. Choose one, or press a picture to see it large.", "ገጾቹ ከማሳያ ድርጅቱ በቀጥታ የተወሰዱ ናቸው። የሚፈልጉትን ይምረጡ፤ ምስሉን ሲጫኑት ጎልቶ ይታያል።"], enlarge: ["See it large", "አጉልተው ይመልከቱ"], close: ["Close", "ዝጋ"],
  tryH: ["Take an order yourself", "ትዕዛዝ ተቀብለው ይሞክሩት"], tryP: ["Tap a few dishes, send them to the kitchen, then take the payment and watch it reach the books.", "ጥቂት ምግቦችን ይምረጡ፣ ወደ ኩሽና ይላኩ፣ ክፍያ ይቀበሉ፤ ከዚያ ሂሳቡ እንዴት እንደሚመዘገብ ይመልከቱ።"],
  waiter: ["Waiter, table 4", "አስተናጋጅ፣ ጠረጴዛ 4"], cook: ["Kitchen", "ኩሽና"], books: ["Books", "የሂሳብ መዝገብ"], emptyOrder: ["Tap a dish to start the order.", "ለመጀመር ምግብ ይምረጡ።"], emptyCook: ["No tickets.", "የሚዘጋጅ ትዕዛዝ የለም።"], emptyBooks: ["Nothing posted yet.", "እስካሁን የተመዘገበ ሂሳብ የለም።"],
  send: ["Send to the kitchen", "ወደ ኩሽና ላክ"], start: ["Start cooking", "ማብሰል ጀምር"], ready: ["Ready", "ዝግጁ"], pay: ["Take payment", "ክፍያ ተቀበል"], again: ["Start again", "እንደገና ጀምር"], total: ["Total with service charge and VAT", "ጠቅላላ ድምር (የአገልግሎት ክፍያና ተ.እ.ታን ጨምሮ)"], stCook: ["In the kitchen", "ኩሽና ውስጥ ነው"], stReady: ["Ready to serve", "ለመቅረብ ዝግጁ ነው"], stPaid: ["Paid in cash", "በጥሬ ገንዘብ ተከፍሏል"],
  aCash: ["Cash", "ጥሬ ገንዘብ"], aSales: ["Sales", "ሽያጭ"], aService: ["Service charge 10%", "የአገልግሎት ክፍያ 10%"], aVat: ["VAT 15%", "ተ.እ.ታ 15%"], tryNote: ["A small model of Gebeta that runs on this page. In Gebeta the books are posted when the cashier closes the shift.", "ይህ በዚህ ገጽ ላይ ብቻ የሚሠራ አነስተኛ ናሙና ነው። በገበታ ሂሳቡ የሚመዘገበው ካሸሩ ፈረቃውን ሲዘጋ ነው።"],
  phoneH: ["The phone is enough", "ስልክዎ ብቻ ይበቃል"], phoneP: ["Staff open their payslips and ask for leave. Waiters see their tables and take orders. Nothing to install: it opens in the browser.", "ሠራተኞች የደመወዝ መግለጫቸውን ያያሉ፣ ፈቃድም ይጠይቃሉ። አስተናጋጆች ጠረጴዛቸውን ይከታተላሉ፣ ትዕዛዝም ይቀበላሉ። ምንም መጫን አያስፈልግም፤ በስልኩ ብራውዘር ይከፈታል።"], phone1: ["A payslip", "የደመወዝ መግለጫ"], phone2: ["The till on a waiter's phone", "የሽያጭ ስክሪን በአስተናጋጅ ስልክ"], statsH: ["Gebeta in numbers", "ገበታ በቁጥር"],
  title: ["Gebeta ERP", "ገበታ ኢአርፒ"],
  description: ["Business software for Ethiopian companies: accounting, payroll, HR, stock, sales, purchasing, manufacturing, restaurant, cash and assets, in Amharic and English.", "ለኢትዮጵያ ድርጅቶች የተዘጋጀ የንግድ ሥራ ሶፍትዌር፦ ሂሳብ፣ ደመወዝ፣ የሰው ኃይል፣ ክምችት፣ ሽያጭ፣ ግዢ፣ ማምረቻ፣ ምግብ ቤት፣ ጥሬ ገንዘብ እና ቋሚ ንብረት፤ በአማርኛና በእንግሊዝኛ።"],
  brand: ["Gebeta", "ገበታ"], menu: ["Main", "ዋና"],
  navDocs: ["Manuals", "መመሪያዎች"], userManual: ["User manual", "የተጠቃሚ መመሪያ"], devManual: ["Developer manual", "የገንቢ መመሪያ"],
  navModules: ["Modules", "ሞጁሎች"], navRules: ["Ethiopian rules", "የኢትዮጵያ ሕግ"], navRest: ["Restaurant", "ምግብ ቤት"], navAsk: ["Questions", "ጥያቄዎች"], navContact: ["Contact", "ያግኙን"], other: ["አማርኛ", "English"],
  h1: ["Business software made for Ethiopia", "ለኢትዮጵያ ድርጅቶች የተሠራ ሶፍትዌር"],
  lead: ["Gebeta is the shared table. Accounting, payroll, stock, people and your restaurant sit around one set of records, in Amharic and English.", "ገበታ ሁሉም በአንድነት የሚቀርብበት ማዕድ ነው። ሂሳብ፣ ደመወዝ፣ ክምችት፣ የሰው ኃይል እና ምግብ ቤት አንድ የጋራ መረጃ ይጠቀማሉ፤ በአማርኛና በእንግሊዝኛ።"],
  demo: ["Ask for a demonstration", "በተግባር እንዲታይዎ ይጠይቁ"], see: ["See the modules", "ሞጁሎቹን ይመልከቱ"], today: ["Today is", "ዛሬ"], tray: ["A shared tray with the fourteen modules of Gebeta as dishes", "አሥራ አራቱ የገበታ ሞጁሎች እንደ ወጥ የቀረቡበት ማዕድ"],
  modulesH: ["Fourteen modules. Take the ones you need.", "አሥራ አራት ሞጁሎች፤ የሚፈልጉትን ብቻ ይምረጡ"], modulesP: ["Each one works alone. Together they pass work to each other, so nothing is typed twice.", "እያንዳንዱ ለብቻው ይሠራል። ሲቀናጁ ደግሞ መረጃ ይለዋወጣሉ፤ አንድን ነገር ሁለት ጊዜ መመዝገብ አያስፈልግም።"],
  rulesH: ["The tax table is already inside", "የግብር ስሌቱ አብሮት ተሠርቷል"], rulesP: ["Type a monthly basic salary and see what Gebeta would put on the slip.", "ወርኃዊ መሠረታዊ ደመወዝ ያስገቡ፤ ገበታ በደመወዝ መግለጫው ላይ የሚያሰላውን ይመልከቱ።"],
  basic: ["Basic salary in birr", "መሠረታዊ ደመወዝ በብር"], tax: ["Income tax", "የገቢ ግብር"], pension: ["Employee pension, 7%", "የሠራተኛው የጡረታ መዋጮ፣ 7%"], net: ["Net pay", "የተጣራ ክፍያ"], employer: ["The employer also pays 11% pension:", "አሠሪው የሚከፍለው ተጨማሪ የጡረታ መዋጮ (11%)፦"], birr: ["birr", "ብር"],
  calcNote: ["An estimate for a basic salary with no allowances, on the income tax table in Gebeta (first 2,000 birr exempt). Confirm the rates with your tax adviser.", "ይህ አበል የሌለው መሠረታዊ ደመወዝ ግምታዊ ስሌት ነው፤ በገበታ ውስጥ ባለው የገቢ ግብር ተመን (የመጀመሪያው 2,000 ብር ከግብር ነፃ) የተሠራ። ተመኖቹን ከግብር አማካሪዎ ጋር ያረጋግጡ።"],
  restH: ["For restaurants, cafés and bars", "ለምግብ ቤቶች፣ ለካፌዎችና ለባሮች"], restP: ["Waiters take orders on a phone or tablet, the kitchen sees them at once, and the cashier takes payment on a touch screen.", "አስተናጋጆች በስልክ ወይም በታብሌት ትዕዛዝ ይቀበላሉ፤ ትዕዛዙ ወዲያውኑ ኩሽና ይደርሳል፤ ካሸሩ በንክኪ ስክሪን ክፍያ ይቀበላል።"],
  stepsH: ["Start small and plug in more", "በትንሹ ይጀምሩ፤ ሲያስፈልግዎ ይጨምሩ"], askH: ["Questions companies ask", "ድርጅቶች በብዛት የሚጠይቋቸው ጥያቄዎች"],
  contactH: ["See it with your own figures", "በራስዎ ድርጅት ቁጥሮች ይመልከቱት"], contactP: ["Tell us what your company does and which module you would start with. We will show you Gebeta working.", "ድርጅትዎ ምን እንደሚሠራ እና በየትኛው ሞጁል መጀመር እንደሚፈልጉ ይንገሩን። ገበታ እንዴት እንደሚሠራ በተግባር እናሳይዎታለን።"],
  soon: ["Phone and e-mail will be added here before the site opens.", "ስልክና ኢሜይል ድረ ገጹ ከመከፈቱ በፊት እዚህ ይገባሉ።"], phone: ["Phone", "ስልክ"], email: ["E-mail", "ኢሜይል"], telegram: ["Telegram", "ቴሌግራም"], address: ["Address", "አድራሻ"],
  sample: ["Screens show a made-up demonstration company.", "በምስሎቹ ላይ የሚታየው ድርጅት ለማሳያ ብቻ የተፈጠረ ነው።"], by: ["Gebeta is made by {company}", "ገበታ የ{company} ምርት ነው"],
};
