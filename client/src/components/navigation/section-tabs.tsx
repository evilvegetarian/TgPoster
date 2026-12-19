import type {ComponentType} from "react"
import {Link} from "react-router-dom"
import {cn} from "@/lib/utils"

export interface SectionTabItem {
    label: string
    to: string
    active: boolean
    icon?: ComponentType<{className?: string}>
}

interface SectionTabsProps {
    items: ReadonlyArray<SectionTabItem>
    className?: string
}

export function SectionTabs({items, className}: SectionTabsProps) {
    return (
        <nav
            aria-label="Подразделы"
            className={cn(
                "inline-flex flex-wrap items-center gap-1 rounded-lg bg-muted p-1 text-muted-foreground",
                className,
            )}
        >
            {items.map((item) => {
                const Icon = item.icon
                return (
                    <Link
                        key={item.to}
                        to={item.to}
                        aria-current={item.active ? "page" : undefined}
                        className={cn(
                            "inline-flex items-center justify-center gap-1.5 whitespace-nowrap rounded-md px-2.5 py-1 text-sm font-medium transition-all",
                            item.active
                                ? "bg-background text-foreground shadow-sm"
                                : "hover:text-foreground",
                        )}
                    >
                        {Icon && <Icon className="h-3.5 w-3.5"/>}
                        <span>{item.label}</span>
                    </Link>
                )
            })}
        </nav>
    )
}
