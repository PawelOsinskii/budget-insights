export type Category = { id: string; name: string; icon: string; income: boolean; essential: boolean }
export type CategoryTotal = { categoryId: string; name: string; icon: string; amount: number; count: number; share: number }
export type DayPoint = { date: string; expenses: number; cumulativeBalance: number }
export type MonthSummary = {
  year: number; month: number; income: number; expenses: number; balance: number; savingsRate: number
  categories: CategoryTotal[]; days: DayPoint[]
}
export type MonthTrend = { year: number; month: number; income: number; expenses: number; balance: number }
export type Insight = { kind: 'small' | 'growth' | 'subscriptions'; title: string; detail: string; yearlySaving: number; categoryId: string | null }
export type Subscription = { name: string; categoryId: string; monthlyAmount: number; yearlyAmount: number; months: number; lastPayment: string }
export type CategoryAverage = { categoryId: string; name: string; icon: string; monthlyAverage: number; essential: boolean }
export type MonthView = { summary: MonthSummary; insights: Insight[]; subscriptions: Subscription[]; trend: MonthTrend[]; averages: CategoryAverage[] }
export type Tx = {
  id: string; date: string; amount: number; currency: string; description: string; counterparty: string; account: string
  categoryId: string; categoryManual: boolean; isTransfer: boolean; parts: SplitPart[] | null
}
export type SplitPart = { categoryId: string; amount: number }
export type Question = {
  key: string; kind: 'recurring' | 'cash' | 'unknown'; title: string; detail: string; phrase: string; amount: number | null
  count: number; total: number; first: string; last: string; categoryId: string; cadence: string | null; transactionIds: string[]
}
export type CsvMapping = { date: number; description: number; amount?: number | null; counterparty?: number | null; debit?: number | null; credit?: number | null; currency?: number | null; headerRow: number }
export type CsvPreview = { delimiter: string; header: string[]; rows: string[][]; guess: CsvMapping | null }
export type ImportResponse = {
  added: number; duplicates: number; transfers: number; errors: string[]; needsMapping: CsvPreview | null; tooOld: number; cutoff: string | null
}
export type Account = { account: string; count: number; from: string; to: string; personId: string | null; personName: string | null }
export type Mode = 'Single' | 'Family'
export type Person = { id: string; name: string }
export type Household = { configured: boolean; mode: Mode; yearsLimit: number; people: Person[]; cutoff: string }
export type HeatRow = { categoryId: string; name: string; icon: string; values: number[]; maxIndex: number; monthlyAverage: number; total: number; trendPercent: number; essential: boolean }
export type AnomalyCause = { categoryId: string; name: string; icon: string; amount: number; typical: number; extra: number }
export type Anomaly = { year: number; month: number; expenses: number; typical: number; percent: number; causes: AnomalyCause[] }
export type Stats = {
  stats: { months: MonthTrend[]; heat: HeatRow[]; anomalies: Anomaly[]; averageExpenses: number; averageIncome: number; averageBalance: number; depositsNet: number }
  people: { name: string; expenses: number; categories: { categoryId: string; amount: number }[] }[]
}
export type PlanEntry = { key: string; title: string; detail: string; yearly: number; categoryId: string | null; chosen: boolean }
export type Plan = { items: PlanEntry[]; chosenYearly: number; chosenMonthly: number }
export type MerchantInfo = { phrase: string; name: string; count: number; total: number }
export type Suggestion = { phrase: string; name: string; categoryId: string; confidence: 'high' | 'medium' | 'low'; note: string; count: number; total: number }
export type ParseResponse = { suggestions: Suggestion[]; errors: string[] }
export type FixedPayment = { key: string; name: string; categoryId: string; monthly: number; lastPayment: string | null; start: string | null; end: string | null; manual: boolean }
export type OneOff = { transactionId: string; date: string; name: string; categoryId: string; amount: number; included: boolean }
export type Forecast = {
  settings: { windowMonths: number; years: number; goal: number | null }
  result: {
    pace: { windowMonths: number; monthly: number; average: number; average12: number; months: { year: number; month: number; balance: number; adjusted: number }[]; oneOffs: OneOff[] }
    planMonthly: number
    points: { month: string; base: number; withPlan: number }[]
    steps: { month: string; change: number; name: string }[]
    baseTotal: number; planTotal: number; goal: number | null; goalBase: string | null; goalPlan: string | null
  }
  fixed: FixedPayment[]
}
export type Rule = { id: number; phrase: string; categoryId: string; amount: number | null }
