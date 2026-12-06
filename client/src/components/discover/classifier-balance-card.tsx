import type {ReactNode} from "react"
import {AlertCircle, AlertTriangle, Bell, Clock, Wallet} from "lucide-react"
import {Badge} from "@/components/ui/badge"
import {Card, CardContent} from "@/components/ui/card"
import {Progress} from "@/components/ui/progress"
import {formatDateTime, formatRelative} from "@/components/discover/format"
import {
    ClassifierBalanceStatus,
    type ClassifierBalanceResponse,
} from "@/api/endpoints/tgPosterAPI.schemas"

const BALANCE_STATUS_META: Record<ClassifierBalanceStatus, {label: string; accent: string; icon: ReactNode}> = {
    NotChecked: {
        label: "Ещё не проверялся",
        accent: "bg-muted text-muted-foreground",
        icon: <Clock className="h-4 w-4"/>,
    },
    Ok: {
        label: "Ключ активен",
        accent: "bg-emerald-100 text-emerald-700",
        icon: <Wallet className="h-4 w-4"/>,
    },
    Low: {
        label: "Остаток ниже порога",
        accent: "bg-amber-100 text-amber-700",
        icon: <AlertTriangle className="h-4 w-4"/>,
    },
    Exhausted: {
        label: "Лимит исчерпан",
        accent: "bg-red-100 text-red-700",
        icon: <AlertCircle className="h-4 w-4"/>,
    },
    LimitNotSet: {
        label: "Не задан Credit Limit на ключе",
        accent: "bg-amber-100 text-amber-700",
        icon: <AlertTriangle className="h-4 w-4"/>,
    },
    Disabled: {
        label: "Ключ отключён",
        accent: "bg-red-100 text-red-700",
        icon: <AlertCircle className="h-4 w-4"/>,
    },
    Error: {
        label: "Ошибка проверки ключа",
        accent: "bg-red-100 text-red-700",
        icon: <AlertCircle className="h-4 w-4"/>,
    },
}

function formatUsd(value: number | null | undefined): string {
    if (value == null) return "—"
    if (value === 0 || Math.abs(value) >= 0.01) {
        return `$${value.toFixed(2)}`
    }
    return `$${Number(value.toFixed(4))}`
}

function formatDaysEstimate(remaining: number | null | undefined, daily: number | null | undefined): string | null {
    if (remaining == null || remaining <= 0 || daily == null || daily <= 0) return null
    const days = remaining / daily
    return days < 1 ? "меньше дня" : `≈ ${Math.floor(days)} дн.`
}

// Карточка состояния лимита и расхода API-ключа OpenRouter классификатора
export function ClassifierBalanceCard({balance}: {balance: ClassifierBalanceResponse}) {
    const meta = BALANCE_STATUS_META[balance.status]
    const hasLimit = balance.limitUsd != null && balance.limitUsd > 0 && balance.limitRemainingUsd != null
    const remainingPercent = hasLimit
        ? Math.max(0, Math.min(100, Math.round((balance.limitRemainingUsd! / balance.limitUsd!) * 100)))
        : 0
    const daysEstimate = formatDaysEstimate(balance.limitRemainingUsd, balance.usageDailyUsd)

    return (
        <Card>
            <CardContent className="pt-6 space-y-3">
                <div className="flex flex-wrap items-center justify-between gap-3">
                    <div className="flex items-center gap-3 min-w-0">
                        <div className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-full ${meta.accent}`}>
                            {meta.icon}
                        </div>
                        <div className="min-w-0">
                            <div className="flex flex-wrap items-center gap-2">
                                <p className="text-sm font-medium">
                                    OpenRouter: {meta.label}
                                    {balance.limitRemainingUsd != null && ` · остаток ${formatUsd(balance.limitRemainingUsd)}`}
                                    {balance.limitUsd != null && ` из ${formatUsd(balance.limitUsd)}`}
                                </p>
                                {balance.isAlertEnabled && balance.alertThresholdUsd != null && (
                                    <Badge variant="outline" className="gap-1 font-normal text-xs">
                                        <Bell className="h-3 w-3"/>
                                        порог {formatUsd(balance.alertThresholdUsd)}
                                    </Badge>
                                )}
                            </div>
                            {balance.status === ClassifierBalanceStatus.Error && balance.lastError && (
                                <p className="text-xs text-red-600 truncate" title={balance.lastError}>
                                    {balance.lastError}
                                </p>
                            )}
                            {balance.status === ClassifierBalanceStatus.LimitNotSet && (
                                <p className="text-xs text-muted-foreground">
                                    Задайте Credit Limit в настройках ключа OpenRouter, чтобы отслеживать остаток
                                </p>
                            )}
                            {balance.status !== ClassifierBalanceStatus.NotChecked
                                && balance.status !== ClassifierBalanceStatus.Error && (
                                <div className="flex flex-wrap gap-x-3 gap-y-0.5 text-xs text-muted-foreground mt-0.5">
                                    {balance.label && <span>Ключ: {balance.label}</span>}
                                    <span>За сутки: {formatUsd(balance.usageDailyUsd)}</span>
                                    <span>За неделю: {formatUsd(balance.usageWeeklyUsd)}</span>
                                    <span>За месяц: {formatUsd(balance.usageMonthlyUsd)}</span>
                                    <span>Всего: {formatUsd(balance.usageUsd)}</span>
                                    {daysEstimate && <span>Хватит: {daysEstimate}</span>}
                                </div>
                            )}
                        </div>
                    </div>
                    <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
                        <span>
                            Проверено: {balance.checkedAt
                                ? `${formatDateTime(balance.checkedAt)} (${formatRelative(balance.checkedAt)})`
                                : "—"}
                        </span>
                    </div>
                </div>
                {hasLimit && (
                    <div className="space-y-1">
                        <Progress value={remainingPercent}/>
                        <p className="text-xs text-muted-foreground">
                            Доступно {remainingPercent}% от лимита{balance.limitReset ? ` · сброс: ${balance.limitReset}` : ""}
                        </p>
                    </div>
                )}
            </CardContent>
        </Card>
    )
}
