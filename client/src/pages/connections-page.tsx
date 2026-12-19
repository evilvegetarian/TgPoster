import {useState} from "react"
import {useSearchParams} from "react-router-dom"
import {
    Bot,
    ChevronDown,
    Network,
    Share2,
    Smartphone,
    Sparkles,
    Youtube,
} from "lucide-react"
import {Button} from "@/components/ui/button"
import {Collapsible, CollapsibleContent, CollapsibleTrigger} from "@/components/ui/collapsible"
import {Tabs, TabsContent, TabsList, TabsTrigger} from "@/components/ui/tabs"
import {TelegramBotListComponent} from "@/components/telegram-bot/telegram-bot-list-component"
import {TelegramBotCreateDialog} from "@/components/telegram-bot/telegram-bot-create-dialog"
import {TelegramAccountListComponent} from "@/components/telegram-account/telegram-account-list-component"
import {TelegramAccountCreateDialog} from "@/components/telegram-account/telegram-account-create-dialog"
import {TelegramAccountImportDialog} from "@/components/telegram-account/telegram-account-import-dialog"
import {TelegramAccountInstructions} from "@/components/telegram-account/telegram-account-instructions"
import {SocialAccountList} from "@/components/social-account/social-account-list"
import {BlueskyConnectDialog} from "@/components/social-account/bluesky-connect-dialog"
import {YouTubeAccountSection} from "@/components/youtube-account/youtube-account-section"
import {CreateOpenRouterComponent} from "@/pages/openrouterpage/create-open-router-component"
import {OpenRouterListComponent} from "@/pages/openrouterpage/open-router-list-component"
import {ProxyListComponent} from "@/components/proxy/proxy-list-component"
import {ProxyCreateDialog} from "@/components/proxy/proxy-create-dialog"
import {cn} from "@/lib/utils"

type ConnectionsTab = "bots" | "telegram" | "social" | "youtube" | "openrouter" | "proxies"

const VALID_TABS: ReadonlyArray<ConnectionsTab> = [
    "bots",
    "telegram",
    "social",
    "youtube",
    "openrouter",
    "proxies",
]

function parseTab(value: string | null): ConnectionsTab {
    return VALID_TABS.includes(value as ConnectionsTab) ? (value as ConnectionsTab) : "bots"
}

export function ConnectionsPage() {
    const [searchParams, setSearchParams] = useSearchParams()
    const [tgInstructionsOpen, setTgInstructionsOpen] = useState(false)
    const tab = parseTab(searchParams.get("tab"))

    const handleTabChange = (value: string) => {
        setSearchParams(value === "bots" ? {} : {tab: value}, {replace: true})
    }

    return (
        <div className="space-y-6">
            <div>
                <h1 className="text-2xl font-bold tracking-tight">Подключения</h1>
                <p className="text-sm text-muted-foreground mt-1">
                    Боты, аккаунты, соцсети, AI-модели и прокси
                </p>
            </div>

            <Tabs value={tab} onValueChange={handleTabChange} className="space-y-4">
                <TabsList className="flex-wrap h-auto">
                    <TabsTrigger value="bots" className="gap-1.5">
                        <Bot className="h-3.5 w-3.5"/>
                        TG-боты
                    </TabsTrigger>
                    <TabsTrigger value="telegram" className="gap-1.5">
                        <Smartphone className="h-3.5 w-3.5"/>
                        TG-аккаунты
                    </TabsTrigger>
                    <TabsTrigger value="social" className="gap-1.5">
                        <Share2 className="h-3.5 w-3.5"/>
                        Соцсети
                    </TabsTrigger>
                    <TabsTrigger value="youtube" className="gap-1.5">
                        <Youtube className="h-3.5 w-3.5"/>
                        YouTube
                    </TabsTrigger>
                    <TabsTrigger value="openrouter" className="gap-1.5">
                        <Sparkles className="h-3.5 w-3.5"/>
                        OpenRouter
                    </TabsTrigger>
                    <TabsTrigger value="proxies" className="gap-1.5">
                        <Network className="h-3.5 w-3.5"/>
                        Прокси
                    </TabsTrigger>
                </TabsList>

                <TabsContent value="bots" className="space-y-4">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <p className="text-sm text-muted-foreground">
                            Добавляйте и управляйте Telegram-ботами для публикации постов
                        </p>
                        <TelegramBotCreateDialog/>
                    </div>
                    <TelegramBotListComponent/>
                </TabsContent>

                <TabsContent value="telegram" className="space-y-4">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <p className="text-sm text-muted-foreground">
                            Управляйте Telegram-аккаунтами для парсинга и репостов
                        </p>
                        <div className="flex flex-wrap gap-2">
                            <TelegramAccountImportDialog/>
                            <TelegramAccountCreateDialog/>
                        </div>
                    </div>
                    <Collapsible open={tgInstructionsOpen} onOpenChange={setTgInstructionsOpen}>
                        <CollapsibleTrigger asChild>
                            <Button variant="outline" size="sm" className="gap-1.5">
                                <ChevronDown className={cn("h-4 w-4 transition-transform", tgInstructionsOpen && "rotate-180")}/>
                                Инструкция по получению API ID и API Hash
                            </Button>
                        </CollapsibleTrigger>
                        <CollapsibleContent className="pt-3">
                            <TelegramAccountInstructions/>
                        </CollapsibleContent>
                    </Collapsible>
                    <TelegramAccountListComponent/>
                </TabsContent>

                <TabsContent value="social" className="space-y-4">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <p className="text-sm text-muted-foreground">
                            Подключите аккаунты, чтобы посты из Telegram автоматически уходили в соцсети
                        </p>
                        <BlueskyConnectDialog/>
                    </div>
                    <SocialAccountList/>
                </TabsContent>

                <TabsContent value="youtube" className="space-y-4">
                    <YouTubeAccountSection/>
                </TabsContent>

                <TabsContent value="openrouter" className="space-y-4">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <p className="text-sm text-muted-foreground">
                            Ключи и модели OpenRouter для генерации и обработки постов
                        </p>
                        <CreateOpenRouterComponent/>
                    </div>
                    <OpenRouterListComponent/>
                </TabsContent>

                <TabsContent value="proxies" className="space-y-4">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <p className="text-sm text-muted-foreground">
                            Маршрутизация трафика Telegram-сессий через SOCKS5/HTTP/MTProxy
                        </p>
                        <ProxyCreateDialog/>
                    </div>
                    <ProxyListComponent/>
                </TabsContent>
            </Tabs>
        </div>
    )
}
