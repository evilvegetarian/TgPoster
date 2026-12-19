import {Link, useLocation} from "react-router-dom"
import {Bot, LogIn, LogOut, UserPlus} from "lucide-react"

import {
    Sidebar,
    SidebarContent,
    SidebarFooter,
    SidebarGroup,
    SidebarGroupContent,
    SidebarGroupLabel,
    SidebarHeader,
    SidebarMenu,
    SidebarMenuButton,
    SidebarMenuItem,
    SidebarRail,
} from "@/components/ui/sidebar"
import {useAuth} from "@/auth-context.tsx"
import {isNavItemActive, NAV_GROUPS} from "@/navigation.ts"

const PUBLIC_ITEMS = [
    {
        title: "Войти",
        path: "/login",
        icon: LogIn,
    },
    {
        title: "Регистрация",
        path: "/register",
        icon: UserPlus,
    },
]

export function SideBar() {
    const location = useLocation()
    const {isAuthenticated} = useAuth()

    return (
        <Sidebar collapsible="icon">
            <SidebarHeader className="p-4">
                <Link to="/" className="flex items-center gap-2 overflow-hidden">
                    <Bot className="h-6 w-6 shrink-0 text-primary"/>
                    <span className="font-semibold text-lg truncate group-data-[collapsible=icon]:hidden">
                        TgPoster
                    </span>
                </Link>
            </SidebarHeader>
            <SidebarContent>
                {isAuthenticated ? (
                    NAV_GROUPS.map((group) => (
                        <SidebarGroup key={group.label}>
                            <SidebarGroupLabel>{group.label}</SidebarGroupLabel>
                            <SidebarGroupContent>
                                <SidebarMenu>
                                    {group.items.map((item) => (
                                        <SidebarMenuItem key={item.path}>
                                            <SidebarMenuButton
                                                asChild
                                                tooltip={item.title}
                                                isActive={isNavItemActive(item, location.pathname)}
                                            >
                                                <Link to={item.path}>
                                                    <item.icon className="h-4 w-4"/>
                                                    <span>{item.title}</span>
                                                </Link>
                                            </SidebarMenuButton>
                                        </SidebarMenuItem>
                                    ))}
                                </SidebarMenu>
                            </SidebarGroupContent>
                        </SidebarGroup>
                    ))
                ) : (
                    <SidebarGroup>
                        <SidebarGroupLabel>Навигация</SidebarGroupLabel>
                        <SidebarGroupContent>
                            <SidebarMenu>
                                {PUBLIC_ITEMS.map((item) => (
                                    <SidebarMenuItem key={item.path}>
                                        <SidebarMenuButton
                                            asChild
                                            tooltip={item.title}
                                            isActive={location.pathname === item.path}
                                        >
                                            <Link to={item.path}>
                                                <item.icon className="h-4 w-4"/>
                                                <span>{item.title}</span>
                                            </Link>
                                        </SidebarMenuButton>
                                    </SidebarMenuItem>
                                ))}
                            </SidebarMenu>
                        </SidebarGroupContent>
                    </SidebarGroup>
                )}
            </SidebarContent>
            {isAuthenticated && (
                <SidebarFooter className="p-2">
                    <SidebarMenu>
                        <SidebarMenuItem>
                            <SidebarMenuButton asChild tooltip="Выход">
                                <Link to="/logout">
                                    <LogOut className="h-4 w-4"/>
                                    <span>Выход</span>
                                </Link>
                            </SidebarMenuButton>
                        </SidebarMenuItem>
                    </SidebarMenu>
                </SidebarFooter>
            )}
            <SidebarRail/>
        </Sidebar>
    )
}
