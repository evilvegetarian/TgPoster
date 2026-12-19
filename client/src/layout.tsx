import {Outlet, useLocation} from "react-router-dom"
import {useTheme} from "next-themes"
import {Moon, Sun} from "lucide-react"
import {SidebarInset, SidebarProvider, SidebarTrigger} from "@/components/ui/sidebar"
import {Separator} from "@/components/ui/separator"
import {Button} from "@/components/ui/button"
import {SideBar} from "@/sidebar.tsx"
import {getRouteTitle} from "@/navigation.ts"

export function Layout() {
    const location = useLocation()
    const {resolvedTheme, setTheme} = useTheme()

    const toggleTheme = () => {
        setTheme(resolvedTheme === "dark" ? "light" : "dark")
    }

    return (
        <SidebarProvider>
            <SideBar/>
            <SidebarInset className="flex-1 min-w-0">
                <header className="sticky top-0 z-20 flex h-14 items-center justify-between gap-4 border-b bg-background/95 px-4 backdrop-blur supports-[backdrop-filter]:bg-background/60 md:px-6">
                    <div className="flex items-center gap-3 min-w-0">
                        <SidebarTrigger/>
                        <Separator orientation="vertical" className="h-4"/>
                        <span className="text-sm font-medium text-foreground truncate">
                            {getRouteTitle(location.pathname)}
                        </span>
                    </div>
                    <Button
                        variant="ghost"
                        size="icon"
                        className="h-8 w-8 shrink-0"
                        onClick={toggleTheme}
                        aria-label="Переключить тему"
                        title="Переключить тему"
                    >
                        <Sun className="h-4 w-4 rotate-0 scale-100 transition-all dark:-rotate-90 dark:scale-0"/>
                        <Moon className="absolute h-4 w-4 rotate-90 scale-0 transition-all dark:rotate-0 dark:scale-100"/>
                    </Button>
                </header>
                <main className="flex-1 p-4 md:p-6">
                    <div className="mx-auto w-full max-w-7xl">
                        <Outlet/>
                    </div>
                </main>
            </SidebarInset>
        </SidebarProvider>
    )
}
